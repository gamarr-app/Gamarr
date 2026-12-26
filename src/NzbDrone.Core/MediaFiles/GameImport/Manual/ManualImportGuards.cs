using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    /// <summary>
    /// The import specifications a manual import still has to pass, although it
    /// skips the decision engine.
    /// </summary>
    internal static class ManualImportGuards
    {
        public static ImportRejection Check(LocalGame localGame, IDiskProvider diskProvider, IIgnoredExtensionService ignoredExtensionService, Logger logger)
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
                    return new ImportRejection(result.Reason, result.Message);
                }
            }

            return null;
        }
    }
}
