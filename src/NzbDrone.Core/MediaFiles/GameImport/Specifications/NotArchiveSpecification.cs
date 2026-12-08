using System.IO;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    /// <summary>
    /// Backstop for the "never import an archive verbatim" guarantee.
    ///
    /// .zip/.rar/.7z stay in <see cref="MediaFileExtensions"/> on purpose —
    /// removing them would stop the parser stripping ".7z" from release titles
    /// and would make archive-wrapped releases invisible in the manual import
    /// modal. So instead: an archive that reached this point without a successful
    /// inspection (unsupported container, zero or several game files inside, a
    /// multi-volume set that is incomplete, protected or damaged) is rejected rather than copied across as-is, where no
    /// library scanner could read it.
    ///
    /// A successful inspection is accepted in either mode — one ROM entry to
    /// pull out, or a PC payload to unpack wholesale into the game folder.
    /// </summary>
    public class NotArchiveSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public NotArchiveSpecification(Logger logger)
        {
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            // The release is an archive (a multi-volume set whose volume is
            // missing, a password protected or damaged one) that the peek could
            // not turn into an import. The message already names the file.
            if (localGame.ArchiveProblem.IsNotNullOrWhiteSpace())
            {
                _logger.Debug("Rejected archive release {0}: {1}", localGame.Path, localGame.ArchiveProblem);

                return ImportSpecDecision.Reject(ImportRejectionReason.ArchiveFile, localGame.ArchiveProblem);
            }

            if (localGame.ArchiveInspection != null)
            {
                return ImportSpecDecision.Accept();
            }

            // A volume of a multi-volume set counts too: copied across on its
            // own it is a fragment nothing can read.
            if (!GameArchiveService.IsArchiveFile(localGame.Path))
            {
                return ImportSpecDecision.Accept();
            }

            var extension = Path.GetExtension(localGame.Path);

            _logger.Debug("Rejected archive with no extractable game file: {0}", localGame.Path);

            return ImportSpecDecision.Reject(ImportRejectionReason.ArchiveFile,
                $"Archive '{extension}' does not contain a single extractable game file, it needs to be extracted manually");
        }
    }
}
