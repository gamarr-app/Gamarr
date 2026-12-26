using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.IndexerSearch
{
    public interface IComponentSearchService
    {
        void SearchForMissingDlcAndUpdates(List<int> queuedGameIds, bool userInvokedSearch);
    }

    /// <summary>
    /// The searches Radarr has no counterpart for: one DLC or update slot of a
    /// game, and what "Search missing" owes games that already have their base.
    /// </summary>
    public class ComponentSearchService : IComponentSearchService, IExecute<GameComponentSearchCommand>
    {
        // A library whose games have never had an update imported is every game
        // in it, and sweeping all of them in one pass is the indexer stampede
        // this cap exists to prevent. Nothing is dropped: the oldest-searched
        // games go first, so successive passes drain the backlog.
        private const int MaxUpdateSweepPerPass = 50;

        private readonly IGameService _gameService;
        private readonly IGameComponentService _componentService;
        private readonly IMediaFileService _mediaFileService;
        private readonly ISearchForReleases _releaseSearchService;
        private readonly IProcessDownloadDecisions _processDownloadDecisions;
        private readonly IGameSearchBackoff _searchBackoff;
        private readonly IGameUpdateSearchService _updateSearchService;
        private readonly Logger _logger;

        public ComponentSearchService(IGameService gameService,
                                      IGameComponentService componentService,
                                      IMediaFileService mediaFileService,
                                      ISearchForReleases releaseSearchService,
                                      IProcessDownloadDecisions processDownloadDecisions,
                                      IGameSearchBackoff searchBackoff,
                                      IGameUpdateSearchService updateSearchService,
                                      Logger logger)
        {
            _gameService = gameService;
            _componentService = componentService;
            _mediaFileService = mediaFileService;
            _releaseSearchService = releaseSearchService;
            _processDownloadDecisions = processDownloadDecisions;
            _searchBackoff = searchBackoff;
            _updateSearchService = updateSearchService;
            _logger = logger;
        }

        public void SearchForMissingDlcAndUpdates(List<int> queuedGameIds, bool userInvokedSearch)
        {
            // Monitored DLC slots without a file are missing too; games-only
            // enumeration never sees them because their game has its base.
            var missingDlc = _componentService.GetMonitoredMissingDlc()
                                              .Where(c => !queuedGameIds.Contains(c.GameId))
                                              .ToList();

            if (missingDlc.Any())
            {
                _logger.ProgressInfo("Performing search for {0} missing DLC component(s)", missingDlc.Count);

                foreach (var slot in missingDlc)
                {
                    SearchForComponent(slot, userInvokedSearch);
                }
            }

            SearchForGamesWithNoUpdateInstalled(queuedGameIds, userInvokedSearch);
        }

        public void Execute(GameComponentSearchCommand message)
        {
            // Find, not Get: the component goes with its game, and either can
            // be deleted while this command sits in the queue.
            var component = _componentService.Find(message.ComponentId);

            if (component == null)
            {
                _logger.Debug("Component with ID {0} no longer exists, skipping search", message.ComponentId);
                return;
            }

            SearchForComponent(component, message.Trigger == CommandTrigger.Manual);
        }

        // A game-wide search returns base, update and DLC releases mixed
        // together; only auto-grab the ones that fill the requested slot.
        internal static List<DownloadDecision> FilterDecisionsToComponent(List<DownloadDecision> decisions, GameComponent component)
        {
            return decisions.Where(d =>
            {
                var contentType = d.RemoteGame?.ParsedGameInfo?.ContentType ?? ReleaseContentType.Unknown;
                var isUpdate = contentType.OccupiesUpdateSlot(d.RemoteGame?.ParsedGameInfo?.Quality);

                switch (component.ComponentType)
                {
                    case GameComponentType.Base:
                        return contentType.IncludesBaseGame() && !isUpdate;

                    case GameComponentType.Update:
                        return isUpdate;

                    case GameComponentType.Dlc:
                        return contentType.OccupiesDlcSlot() && GameComponentMatcher.RemoteGameMatchesDlcSlot(d.RemoteGame, component);

                    default:
                        return false;
                }
            }).ToList();
        }

        private void SearchForComponent(GameComponent component, bool userInvokedSearch)
        {
            try
            {
                var decisions = _releaseSearchService.GameComponentSearch(component.GameId, component.Id, userInvokedSearch, false)
                                                     .GetAwaiter().GetResult();

                var scoped = FilterDecisionsToComponent(decisions, component);

                _logger.ProgressInfo("Component search for {0} returned {1} reports, {2} match the component", component.Title, decisions.Count, scoped.Count);

                var processed = _processDownloadDecisions.ProcessDecisions(scoped).GetAwaiter().GetResult();

                _logger.ProgressInfo("Completed component search for {0}. {1} reports downloaded.", component.Title, processed.Grabbed.Count);
            }
            catch (ModelNotFoundException ex)
            {
                // Same race as the bulk loop: the component's game can go away
                // mid-search, and the component goes with it.
                _logger.Debug(ex, "Game [{0}] was deleted during the component search, skipping {1}", component.GameId, component.Title);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to search for component: {0}", component.Title);
            }
        }

        // A game with a base file and no update of any kind has never had an
        // update imported, and nothing else will ever surface one for it: RSS
        // only reports new uploads, so an update released before the game was
        // added is invisible to it, and the game stops being "missing" the
        // moment its base file arrives (#210). Once a game does carry an
        // update, only a newer one would upgrade it — and a newer one is a new
        // upload, which RSS does see — so this set is self-draining.
        private void SearchForGamesWithNoUpdateInstalled(List<int> queuedGameIds, bool userInvokedSearch)
        {
            var games = (_gameService.GetAllGames() ?? new List<Game>())
                .Where(g => g.Monitored && g.MonitorUpdates && !queuedGameIds.Contains(g.Id))
                .ToList();

            if (!games.Any())
            {
                return;
            }

            var filesByGame = (_mediaFileService.GetFilesByGames(games.Select(g => g.Id)) ?? new List<GameFile>())
                .GroupBy(f => f.GameId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var candidates = games
                .Where(g => filesByGame.TryGetValue(g.Id, out var files) &&
                            files.Any(GameFileUnit.IsBase) &&
                            !files.Any(GameFileUnit.IsUpdate))
                .Where(g => userInvokedSearch || !_searchBackoff.ShouldSkip(g))
                .OrderBy(g => g.LastSearchTime ?? DateTime.MinValue)
                .Take(MaxUpdateSweepPerPass)
                .ToList();

            if (!candidates.Any())
            {
                return;
            }

            _logger.ProgressInfo("Performing update search for {0} game(s) with no update installed", candidates.Count);

            foreach (var game in candidates)
            {
                _updateSearchService.SearchForUpdatesAndMissingDlc(game.Id, userInvokedSearch);
            }
        }
    }
}
