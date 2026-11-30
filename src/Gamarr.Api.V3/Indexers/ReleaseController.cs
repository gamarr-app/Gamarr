using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Games;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Validation;
using Gamarr.Http;
using HttpStatusCode = System.Net.HttpStatusCode;

namespace Gamarr.Api.V3.Indexers
{
    [V3ApiController]
    public class ReleaseController : ReleaseControllerBase
    {
        private readonly IFetchAndParseRss _rssFetcherAndParser;
        private readonly ISearchForReleases _releaseSearchService;
        private readonly IMakeDownloadDecision _downloadDecisionMaker;
        private readonly IPrioritizeDownloadDecision _prioritizeDownloadDecision;
        private readonly IDownloadService _downloadService;
        private readonly IGameService _gameService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        private readonly ICached<RemoteGame> _remoteGameCache;

        public ReleaseController(IFetchAndParseRss rssFetcherAndParser,
                             ISearchForReleases releaseSearchService,
                             IMakeDownloadDecision downloadDecisionMaker,
                             IPrioritizeDownloadDecision prioritizeDownloadDecision,
                             IDownloadService downloadService,
                             IGameService gameService,
                             ICacheManager cacheManager,
                             IQualityProfileService qualityProfileService,
                             IEventAggregator eventAggregator,
                             Logger logger)
            : base(qualityProfileService)
        {
            _rssFetcherAndParser = rssFetcherAndParser;
            _releaseSearchService = releaseSearchService;
            _downloadDecisionMaker = downloadDecisionMaker;
            _prioritizeDownloadDecision = prioritizeDownloadDecision;
            _downloadService = downloadService;
            _gameService = gameService;
            _eventAggregator = eventAggregator;
            _logger = logger;

            PostValidator.RuleFor(s => s.IndexerId).ValidId();
            PostValidator.RuleFor(s => s.Guid).NotEmpty();

            _remoteGameCache = cacheManager.GetCache<RemoteGame>(GetType(), "remoteGames");
        }

        [HttpPost]
        [Consumes("application/json")]
        public async Task<object> DownloadRelease([FromBody] ReleaseResource release)
        {
            var remoteGame = _remoteGameCache.Find(GetCacheKey(release));

            if (remoteGame == null)
            {
                _logger.Debug("Couldn't find requested release in cache, it either expired or was never cached because it did not come from a Gamarr search.");

                throw new NzbDroneClientException(HttpStatusCode.NotFound, "Couldn't find requested release in Gamarr's search cache, search again if it came from a Gamarr search, otherwise push it to /api/v3/release/push");
            }

            try
            {
                if (release.ShouldOverride == true)
                {
                    if (release.GameId == null)
                    {
                        throw new NzbDroneClientException(HttpStatusCode.BadRequest, "Game must be provided when overriding a grab");
                    }

                    if (release.Quality == null)
                    {
                        throw new NzbDroneClientException(HttpStatusCode.BadRequest, "Quality must be provided when overriding a grab");
                    }

                    if (release.Languages == null)
                    {
                        throw new NzbDroneClientException(HttpStatusCode.BadRequest, "Languages must be provided when overriding a grab");
                    }

                    // Clone the remote episode so we don't overwrite anything on the original
                    remoteGame = new RemoteGame
                    {
                        Release = remoteGame.Release,
                        ParsedGameInfo = remoteGame.ParsedGameInfo.JsonClone(),
                        GameRequested = remoteGame.GameRequested,
                        DownloadAllowed = remoteGame.DownloadAllowed,
                        SeedConfiguration = remoteGame.SeedConfiguration,
                        CustomFormats = remoteGame.CustomFormats,
                        CustomFormatScore = remoteGame.CustomFormatScore,
                        GameMatchType = remoteGame.GameMatchType,
                        ComponentId = remoteGame.ComponentId,
                        ReleaseSource = remoteGame.ReleaseSource
                    };

                    remoteGame.Game = _gameService.GetGame(release.GameId!.Value);
                    remoteGame.ParsedGameInfo.Quality = release.Quality;
                    remoteGame.Languages = release.Languages;
                }

                if (remoteGame.Game == null)
                {
                    if (release.GameId.HasValue)
                    {
                        var game = _gameService.GetGame(release.GameId.Value);

                        remoteGame.Game = game;
                    }
                    else
                    {
                        throw new NzbDroneClientException(HttpStatusCode.NotFound, "Unable to find matching game, will need to be manually provided");
                    }
                }

                await _downloadService.DownloadReport(remoteGame, release.DownloadClientId);
            }
            catch (IndexerBlockedException ex)
            {
                // Specific arm first: this one derives from ReleaseDownloadException but nothing
                // was sent, so it must not be recorded as a failed grab. The message names the
                // indexer and when it frees up, which is the only useful thing to say here.
                _logger.Warn(ex.Message);

                throw new NzbDroneClientException(HttpStatusCode.Conflict, ex.Message);
            }
            catch (ReleaseDownloadException ex)
            {
                _logger.Error(ex, ex.Message);

                // An interactive grab that failed used to leave no trace anywhere but the log:
                // no history row, and nothing counting towards the repeated-failure cap. Every
                // other grab entry point records one, so this one does too.
                _eventAggregator.PublishEvent(new GameGrabFailedEvent(remoteGame, ex.Message));

                throw new NzbDroneClientException(HttpStatusCode.Conflict, ex.Message);
            }
            catch (DownloadClientException ex)
            {
                // The download client was unreachable, rejected our credentials or answered with
                // an error. DownloadService maps the refused-release case to a release-scoped
                // exception; whatever else is left is a client problem the user has to fix, and
                // used to escape as an unhandled 500 logged at Fatal. Not recorded as a failed
                // grab, matching the automatic path, which stores these for retry instead.
                _logger.Warn(ex, "Download client failed while grabbing release: {0}", ex.Message);

                throw new NzbDroneClientException(HttpStatusCode.Conflict, ex.Message);
            }

            return release;
        }

        [HttpGet]
        [Produces("application/json")]
        public async Task<List<ReleaseResource>> GetReleases(int? gameId, int? componentId)
        {
            if (gameId.HasValue)
            {
                return await GetGameReleases(gameId.Value, componentId);
            }

            return await GetRss();
        }

        private async Task<List<ReleaseResource>> GetGameReleases(int gameId, int? componentId)
        {
            try
            {
                var decisions = componentId.HasValue
                    ? await _releaseSearchService.GameComponentSearch(gameId, componentId.Value, true, true)
                    : await _releaseSearchService.GameSearch(gameId, true, true);
                var prioritizedDecisions = _prioritizeDownloadDecision.PrioritizeDecisionsForGames(decisions);

                return MapDecisions(prioritizedDecisions);
            }
            catch (SearchFailedException ex)
            {
                throw new NzbDroneClientException(HttpStatusCode.BadRequest, ex.Message);
            }
            catch (ModelNotFoundException ex)
            {
                throw new NzbDroneClientException(HttpStatusCode.NotFound, ex.Message);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Game search failed: " + ex.Message);
                throw new NzbDroneClientException(HttpStatusCode.InternalServerError, ex.Message);
            }
        }

        private async Task<List<ReleaseResource>> GetRss()
        {
            var reports = await _rssFetcherAndParser.Fetch();
            var decisions = _downloadDecisionMaker.GetRssDecision(reports);
            var prioritizedDecisions = _prioritizeDownloadDecision.PrioritizeDecisionsForGames(decisions);

            return MapDecisions(prioritizedDecisions);
        }

        protected override ReleaseResource MapDecision(DownloadDecision decision, int initialWeight)
        {
            var resource = base.MapDecision(decision, initialWeight);
            _remoteGameCache.Set(GetCacheKey(resource), decision.RemoteGame, TimeSpan.FromMinutes(30));

            return resource;
        }

        private string GetCacheKey(ReleaseResource resource)
        {
            return string.Concat(resource.IndexerId, "_", resource.Guid);
        }
    }
}
