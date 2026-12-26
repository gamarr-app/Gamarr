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
            SearchForGameIds(message.GameIds, message.Trigger == CommandTrigger.Manual);
        }

        /// <summary>
        /// Radarr-compatible alias for GamesSearchCommand.
        /// Allows tools like Decluttarr to trigger searches using Radarr's API format.
        /// </summary>
        public void Execute(MoviesSearchCommand message)
        {
            SearchForGameIds(message.MovieIds, message.Trigger == CommandTrigger.Manual);
        }

        // Lenient lookup: a game can be deleted between the command being
        // queued and executed. A strict Get would throw and abandon every
        // other id in the batch.
        private void SearchForGameIds(List<int> gameIds, bool userInvokedSearch)
        {
            var found = _gameService.FindGames(gameIds);

            if (found.Count != gameIds.Distinct().Count())
            {
                var foundIds = found.Select(g => g.Id).ToHashSet();
                var missing = gameIds.Where(id => !foundIds.Contains(id)).Distinct();

                _logger.Debug("Games with IDs [{0}] no longer exist, skipping search for them", string.Join(", ", missing));
            }

            // A search the user pressed searches whatever they pressed it on.
            // An automatic one (the post-add search, an import list's) leaves
            // out games that are not monitored or not out yet, and says so:
            // "Performing search for 0 games" alone leaves a user whose add
            // dialog asked for a search guessing why nothing happened (#311).
            var games = new List<Game>();

            foreach (var game in found)
            {
                var skipReason = userInvokedSearch ? null : GetAutomaticSearchSkipReason(game);

                if (skipReason == null)
                {
                    games.Add(game);
                    continue;
                }

                _logger.Info("Not searching for {0}: {1}", game, skipReason);
            }

            SearchForBulkGames(games, userInvokedSearch).GetAwaiter().GetResult();
        }

        private static string GetAutomaticSearchSkipReason(Game game)
        {
            if (!game.Monitored)
            {
                return "it is not monitored";
            }

            if (game.IsAvailable())
            {
                return null;
            }

            var releaseDate = game.GetReleaseDate();

            return releaseDate.HasValue
                ? $"it is not available yet (minimum availability {game.MinimumAvailability}, release date {releaseDate.Value:yyyy-MM-dd})"
                : $"it is not available yet (minimum availability {game.MinimumAvailability}, no release date known)";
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
            var searchable = userInvokedSearch ? games : games.Where(g => !_searchBackoff.ShouldSkip(g)).ToList();
            var skipped = games.Count - searchable.Count;

            if (skipped > 0)
            {
                _logger.ProgressInfo("Performing search for {0} games ({1} skipped, still backed off after finding nothing)", searchable.Count, skipped);
            }
            else
            {
                _logger.ProgressInfo("Performing search for {0} games", searchable.Count);
            }

            var downloadedCount = 0;

            foreach (var gameId in searchable.GroupBy(e => e.Id).OrderBy(g => g.Min(m => m.LastSearchTime ?? DateTime.MinValue)))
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

            _logger.ProgressInfo("Completed search for {0} games. {1} reports downloaded.", searchable.Count, downloadedCount);
        }
    }
}
