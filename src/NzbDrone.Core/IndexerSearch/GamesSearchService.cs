using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Games;
using NzbDrone.Core.Queue;

namespace NzbDrone.Core.IndexerSearch
{
    public class GameSearchService : IExecute<GamesSearchCommand>, IExecute<MoviesSearchCommand>, IExecute<MissingGamesSearchCommand>, IExecute<CutoffUnmetGamesSearchCommand>
    {
        private readonly IGameService _gameService;
        private readonly IGameCutoffService _gameCutoffService;
        private readonly ISearchForReleases _releaseSearchService;
        private readonly IProcessDownloadDecisions _processDownloadDecisions;
        private readonly IQueueService _queueService;
        private readonly IGameSearchBackoff _searchBackoff;
        private readonly IComponentSearchService _componentSearch;
        private readonly Logger _logger;

        public GameSearchService(IGameService gameService,
                                   IGameCutoffService gameCutoffService,
                                   ISearchForReleases releaseSearchService,
                                   IProcessDownloadDecisions processDownloadDecisions,
                                   IQueueService queueService,
                                   IGameSearchBackoff searchBackoff,
                                   IComponentSearchService componentSearch,
                                   Logger logger)
        {
            _gameService = gameService;
            _gameCutoffService = gameCutoffService;
            _releaseSearchService = releaseSearchService;
            _processDownloadDecisions = processDownloadDecisions;
            _queueService = queueService;
            _searchBackoff = searchBackoff;
            _componentSearch = componentSearch;
            _logger = logger;
        }

        public void Execute(GamesSearchCommand message)
        {
            var userInvokedSearch = message.Trigger == CommandTrigger.Manual;

            var games = RequestedGames.ForSearch(_gameService, message.GameIds, userInvokedSearch, _logger);

            SearchForBulkGames(games, userInvokedSearch).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Radarr-compatible alias for GamesSearchCommand.
        /// Allows tools like Decluttarr to trigger searches using Radarr's API format.
        /// </summary>
        public void Execute(MoviesSearchCommand message)
        {
            Execute(new GamesSearchCommand { GameIds = message.MovieIds, Trigger = message.Trigger });
        }

        public void Execute(MissingGamesSearchCommand message)
        {
            var pagingSpec = new PagingSpec<Game>
            {
                Page = 1,
                PageSize = 100000,
                SortDirection = SortDirection.Ascending,
                SortKey = "Id"
            };

            pagingSpec.FilterExpressions.Add(v => v.Monitored == true);

            var games = _gameService.GamesWithoutFiles(pagingSpec).Records.ToList();

            var queue = _queueService.GetQueue().Where(q => q.Game != null).Select(q => q.Game.Id).ToList();
            var missing = games.Where(e => !queue.Contains(e.Id)).ToList();

            SearchForBulkGames(missing, message.Trigger == CommandTrigger.Manual).GetAwaiter().GetResult();

            _componentSearch.SearchForMissingDlcAndUpdates(queue, message.Trigger == CommandTrigger.Manual);
        }

        public void Execute(CutoffUnmetGamesSearchCommand message)
        {
            var pagingSpec = new PagingSpec<Game>
            {
                Page = 1,
                PageSize = 100000,
                SortDirection = SortDirection.Ascending,
                SortKey = "Id"
            };

            pagingSpec.FilterExpressions.Add(v => v.Monitored == true);

            var games = _gameCutoffService.GamesWhereCutoffUnmet(pagingSpec).Records.ToList();

            var queue = _queueService.GetQueue().Where(q => q.Game != null).Select(q => q.Game.Id);
            var missing = games.Where(e => !queue.Contains(e.Id)).ToList();

            SearchForBulkGames(missing, message.Trigger == CommandTrigger.Manual).GetAwaiter().GetResult();
        }

        private async Task SearchForBulkGames(List<Game> games, bool userInvokedSearch)
        {
            // A user who pressed Search means now, not "unless we looked recently".
            var requestedCount = games.Count;
            games = userInvokedSearch ? games : games.Where(g => !_searchBackoff.ShouldSkip(g)).ToList();
            var skipped = requestedCount - games.Count;

            if (skipped > 0)
            {
                _logger.ProgressInfo("Performing search for {0} games ({1} skipped, still backed off after finding nothing)", games.Count, skipped);
            }
            else
            {
                _logger.ProgressInfo("Performing search for {0} games", games.Count);
            }

            var downloadedCount = 0;

            foreach (var gameId in games.GroupBy(e => e.Id).OrderBy(g => g.Min(m => m.LastSearchTime ?? DateTime.MinValue)))
            {
                List<DownloadDecision> decisions;

                // The list was loaded when the command started; a long search
                // gives the user plenty of time to delete a game still in it.
                // That is a skip, not a failure — see the catch below for the
                // narrower race this check cannot close.
                if (_gameService.FindGame(gameId.Key) == null)
                {
                    _logger.Debug("Game [{0}] was deleted during the search, skipping", gameId.Key);
                    continue;
                }

                try
                {
                    decisions = await _releaseSearchService.GameSearch(gameId.Key, userInvokedSearch, false);
                }
                catch (ModelNotFoundException ex)
                {
                    _logger.Debug(ex, "Game [{0}] was deleted during the search, skipping", gameId.Key);
                    continue;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Unable to search for game: [{0}]", gameId.Key);
                    continue;
                }

                // Only automatic passes escalate. A manual search that finds
                // nothing still clears an existing backoff if it finds something,
                // but must not deepen one the user is trying to search past.
                if (!userInvokedSearch || decisions.Count > 0)
                {
                    _searchBackoff.Record(gameId.Key, decisions.Count);
                }

                var processDecisions = await _processDownloadDecisions.ProcessDecisions(decisions);

                downloadedCount += processDecisions.Grabbed.Count;
            }

            _logger.ProgressInfo("Completed search for {0} games. {1} reports downloaded.", games.Count, downloadedCount);
        }
    }
}
