using NzbDrone.Core.Games;

namespace NzbDrone.Core.Download.TrackedDownloads
{
    /// <summary>
    /// Whether a game that changed in the library is the game a tracked
    /// download was resolved to, by store id. An id of 0 means unknown.
    /// </summary>
    internal static class TrackedGameMatch
    {
        public static bool SharesStoreId(Game game, Game tracked)
        {
            return (game?.IgdbId > 0 && game.IgdbId == tracked.IgdbId) ||
                   (game?.SteamAppId > 0 && game.SteamAppId == tracked.SteamAppId);
        }
    }
}
