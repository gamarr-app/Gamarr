using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.IndexerSearch
{
    // Which of the games a search command names get searched.
    internal static class RequestedGames
    {
        public static List<Game> ForSearch(IGameService gameService, List<int> gameIds, bool userInvokedSearch, Logger logger)
        {
            // Lenient lookup: a game can be deleted between the command being
            // queued and executed. A strict Get would throw and abandon every
            // other id in the batch.
            var found = gameService.FindGames(gameIds);

            if (found.Count != gameIds.Distinct().Count())
            {
                var foundIds = found.Select(g => g.Id).ToHashSet();
                var missing = gameIds.Where(id => !foundIds.Contains(id)).Distinct();

                logger.Debug("Games with IDs [{0}] no longer exist, skipping search for them", string.Join(", ", missing));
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

                logger.Info("Not searching for {0}: {1}", game, skipReason);
            }

            return games;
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
    }
}
