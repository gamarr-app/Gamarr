using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    /// <summary>
    /// What stops one item of a manual import run. Each check answers with the
    /// failed result to report, or null.
    /// </summary>
    internal static class ManualImportGuards
    {
        // The item can vanish between listing and import (an earlier item
        // moved it, or the download client cleaned up). Skip just this
        // one instead of letting the exception abort the whole batch.
        public static ImportResult CheckStillThere(string path, Game game, IDiskProvider diskProvider, Logger logger)
        {
            if (diskProvider.FolderExists(path) || diskProvider.FileExists(path))
            {
                return null;
            }

            var missingMessage = $"File no longer exists: {path}";

            logger.Warn(missingMessage);

            return new ImportResult(
                new ImportDecision(
                    new LocalGame { Path = path, Game = game },
                    new ImportRejection(ImportRejectionReason.InvalidFilePath, missingMessage)),
                missingMessage);
        }

        // The user may override the quality, version and so on, but not
        // the safety rules: manual import skips the decision engine, so
        // the checks that protect existing files have to be run here.
        // A release for another platform would otherwise replace this
        // entry's base game (and, before #275, its Updates folder), and
        // an archive that could not be inspected would be copied across
        // verbatim.
        public static ImportResult Check(LocalGame localGame, string path, Game game, IDiskProvider diskProvider, IIgnoredExtensionService ignoredExtensionService, Logger logger)
        {
            var guards = new IImportDecisionEngineSpecification[]
            {
                new PlatformMismatchSpecification(logger),
                new NotArchiveSpecification(logger),
                new NotUnfinishedDownloadSpecification(diskProvider, ignoredExtensionService, logger)
            };

            foreach (var guard in guards)
            {
                var result = guard.IsSatisfiedBy(localGame, localGame.DownloadItem);

                if (!result.Accepted)
                {
                    var rejection = new ImportRejection(result.Reason, result.Message);

                    logger.Warn("Manual import of {0} into {1} refused: {2}", path, game, rejection.Message);

                    return new ImportResult(new ImportDecision(localGame, rejection), rejection.Message);
                }
            }

            return null;
        }
    }
}
