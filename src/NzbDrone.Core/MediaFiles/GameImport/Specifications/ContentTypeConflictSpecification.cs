using System.IO;
using NLog;
using NzbDrone.Core.Download;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    /// <summary>
    /// When the file's own Switch title id says it is a base game but the grab
    /// or download name says it is an add-on, identity is ambiguous: importing
    /// it either way risks putting a base game in a DLC folder or the reverse.
    /// Stop and leave it for manual import rather than guess.
    /// </summary>
    public class ContentTypeConflictSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public ContentTypeConflictSpecification(Logger logger)
        {
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            if (!localGame.IsComponentRelease || string.IsNullOrEmpty(localGame.Path))
            {
                return ImportSpecDecision.Accept();
            }

            var fileKind = QualityParser.ParseSwitchTitleIdKind(Path.GetFileName(localGame.Path));

            if (fileKind != ReleaseContentType.BaseGame)
            {
                return ImportSpecDecision.Accept();
            }

            _logger.Debug("{0} has a base-game title id but was grabbed as {1}; needs manual import", localGame.Path, localGame.ContentType);

            return ImportSpecDecision.Reject(
                ImportRejectionReason.ContentTypeConflict,
                "File looks like a base game but the release says {0}; import it manually",
                localGame.ContentType);
        }
    }
}
