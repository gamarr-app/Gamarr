using NLog;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    /// <summary>
    /// A newer game version is imported even where the file ranks lower than the
    /// one it replaces.
    /// </summary>
    internal static class NewerVersionOverride
    {
        public static bool Accepts(IUpgradableSpecification upgradableSpecification, LocalGame localGame, GameVersion existingVersion, string despite, Logger logger)
        {
            var newVersion = localGame.GameVersion;

            if (!upgradableSpecification.IsVersionUpgrade(localGame.Game, existingVersion, newVersion))
            {
                return false;
            }

            logger.Debug("New file has newer game version {0} vs {1}, accepting despite lower {2}", newVersion, existingVersion, despite);

            return true;
        }
    }
}
