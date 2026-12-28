using NLog;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Games;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    // Whether a newer game version is an upgrade, which quality does not say.
    internal static class GameVersionUpgrade
    {
        public static bool IsUpgrade(Game game, GameVersion currentVersion, GameVersion newVersion, IConfigService configService, Logger logger)
        {
            // Per-game opt-out for auto-grabbing updates. The global
            // UpgradeGameVersions toggle (checked below) remains the kill
            // switch; this only tightens it for individual games.
            if (game != null && !game.MonitorUpdates)
            {
                logger.Debug("Updates are not monitored for {0}, not treating newer version as an upgrade", game);
                return false;
            }

            return IsUpgrade(currentVersion, newVersion, configService, logger);
        }

        public static bool IsUpgrade(GameVersion currentVersion, GameVersion newVersion, IConfigService configService, Logger logger)
        {
            // Central opt-out for auto-upgrading to newer game builds. Default on;
            // users who prefer to pin the build they grabbed can disable it under
            // Settings -> Media Management.
            if (!configService.UpgradeGameVersions)
            {
                return false;
            }

            // If new version is null or has no value, it's not an upgrade
            if (newVersion == null || !newVersion.HasValue)
            {
                return false;
            }

            // If current version is null or has no value, any version is an upgrade
            if (currentVersion == null || !currentVersion.HasValue)
            {
                logger.Debug("Current file has no version, new version {0} is an upgrade", newVersion);
                return true;
            }

            var compare = newVersion.CompareTo(currentVersion);

            if (compare > 0)
            {
                logger.Debug("New version {0} is newer than existing version {1}", newVersion, currentVersion);
                return true;
            }

            return false;
        }
    }
}
