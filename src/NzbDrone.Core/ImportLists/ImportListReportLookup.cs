using NLog;
using NzbDrone.Core.Games;
using NzbDrone.Core.ImportLists.ImportListGames;
using NzbDrone.Core.MetadataSource;

namespace NzbDrone.Core.ImportLists
{
    internal static class ImportListReportLookup
    {
        // The metadata of one list report, or null when there is none to store
        public static GameMetadata Resolve(ImportListGame report, IProvideGameInfo gameInfoService, ISearchForNewGame gameSearch, Logger logger, string listName)
        {
            GameMetadata mapped = null;

            // If we have a SteamAppId, use that for lookup first
            if (report.SteamAppId > 0)
            {
                logger.Debug("Looking up game by SteamAppId: {0}", report.SteamAppId);
                mapped = gameInfoService.GetGameBySteamAppId(report.SteamAppId);
            }

            // Fall back to IGDB lookup by title/id if no SteamAppId or Steam lookup failed
            if (mapped == null && (report.IgdbId > 0 || !string.IsNullOrWhiteSpace(report.Title)))
            {
                mapped = gameSearch.MapGameToIgdbGame(new GameMetadata { Title = report.Title, IgdbId = report.IgdbId, Year = report.Year });
            }

            // A lookup miss can hand back the bare report shell unchanged
            // (metadata source proxies fall back to "return the input
            // as-is" when nothing is found upstream), which leaves Title
            // unset. That can't be inserted (GameMetadata.Title is NOT
            // NULL) and must not take the rest of the list's batch down
            // with it.
            if (mapped != null && string.IsNullOrWhiteSpace(mapped.Title))
            {
                logger.Warn("Skipping report with no resolvable title from Import List {0} (IgdbId: {1}, SteamAppId: {2}, Year: {3})", listName, report.IgdbId, report.SteamAppId, report.Year);
                return null;
            }

            return mapped;
        }
    }
}
