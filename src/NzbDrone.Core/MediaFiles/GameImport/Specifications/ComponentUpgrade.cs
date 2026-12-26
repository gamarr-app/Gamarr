using NLog;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    /// <summary>
    /// <see cref="UpgradeSpecification"/> for an add-on release: the file it may
    /// replace is the one in its own <see cref="ComponentSlot"/>, never the base
    /// game's.
    /// </summary>
    public static class ComponentUpgrade
    {
        public static ImportSpecDecision Evaluate(LocalGame localGame, GameFile installed, QualityModelComparer qualityComparer, ProperDownloadTypes downloadPropersAndRepacks, Logger logger)
        {
            var componentType = localGame.ContentType.OccupiesDlcSlot() ? GameComponentType.Dlc : GameComponentType.Update;

            // Nothing in the slot yet, so there is nothing to upgrade and
            // nothing to compare against. A bundle lands once and
            // GameComponentService links it to every slot it covers on the
            // GameFileAddedEvent that follows.
            if (installed == null)
            {
                logger.Debug("No {0} component on disk matches {1}, accepting", componentType, CleanseLogMessage.SanitizeLogParam(localGame.Path));

                return ImportSpecDecision.Accept();
            }

            var qualityCompare = qualityComparer.Compare(localGame.Quality.Quality, installed.Quality.Quality);

            if (qualityCompare < 0)
            {
                logger.Debug("This file isn't a quality upgrade for the installed {0} component. Existing quality: {1}. New Quality {2}. Skipping {3}",
                    componentType,
                    CleanseLogMessage.SanitizeLogParam(installed.Quality.Quality?.ToString()),
                    CleanseLogMessage.SanitizeLogParam(localGame.Quality.Quality?.ToString()),
                    CleanseLogMessage.SanitizeLogParam(localGame.Path));

                return ImportSpecDecision.Reject(ImportRejectionReason.NotQualityUpgrade, "Not an upgrade for the existing {0} component. Existing quality: {1}. New Quality {2}.", componentType, installed.Quality.Quality, localGame.Quality.Quality);
            }

            if (qualityCompare == 0 &&
                downloadPropersAndRepacks != ProperDownloadTypes.DoNotPrefer &&
                localGame.Quality.Revision.CompareTo(installed.Quality.Revision) < 0)
            {
                logger.Debug("This file isn't a quality revision upgrade for the installed {0} component. Skipping {1}", componentType, CleanseLogMessage.SanitizeLogParam(localGame.Path));

                return ImportSpecDecision.Reject(ImportRejectionReason.NotRevisionUpgrade, "Not a quality revision upgrade for the existing {0} component", componentType);
            }

            return ImportSpecDecision.Accept();
        }
    }
}
