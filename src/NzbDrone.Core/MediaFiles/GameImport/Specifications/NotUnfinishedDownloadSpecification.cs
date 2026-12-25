using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    /// <summary>
    /// Rejects an import that still holds files the download client is writing.
    /// Clients give those a temporary extension after the real one
    /// ("setup-1.bin.download") and rename them when they finish, so importing
    /// now would fail halfway through or copy an incomplete game.
    /// </summary>
    public class NotUnfinishedDownloadSpecification : IImportDecisionEngineSpecification
    {
        // qBittorrent's ".parts" is deliberately absent: it holds the pieces of
        // files the user deselected and stays behind after a finished download.
        private static readonly HashSet<string> TemporaryExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            ".download",
            ".crdownload",
            ".part",
            ".aria2",
            ".!qB",
            ".!ut",
            ".bc!"
        };

        private readonly IDiskProvider _diskProvider;
        private readonly IIgnoredExtensionService _ignoredExtensionService;
        private readonly Logger _logger;

        public NotUnfinishedDownloadSpecification(IDiskProvider diskProvider, IIgnoredExtensionService ignoredExtensionService, Logger logger)
        {
            _diskProvider = diskProvider;
            _ignoredExtensionService = ignoredExtensionService;
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            if (localGame.ExistingFile)
            {
                _logger.Debug("{0} is in game folder, skipping unfinished download check", localGame.Path);
                return ImportSpecDecision.Accept();
            }

            var files = _diskProvider.FolderExists(localGame.Path)
                ? _diskProvider.GetFiles(localGame.Path, true)
                : new[] { localGame.Path };

            // Ignored files are left out of the transfer, so they can't hold it up.
            var unfinished = files.FirstOrDefault(f => IsUnfinished(f) && !_ignoredExtensionService.IsIgnored(f));

            if (unfinished == null)
            {
                return ImportSpecDecision.Accept();
            }

            _logger.Debug("[{0}] is still being downloaded", unfinished);

            return ImportSpecDecision.Reject(ImportRejectionReason.UnfinishedDownload,
                $"Download is not finished yet: {Path.GetFileName(unfinished)}");
        }

        // The real extension has to be there too: games ship their own ".part"
        // files (particle effects), which carry no second extension.
        private static bool IsUnfinished(string path)
        {
            return TemporaryExtensions.Contains(Path.GetExtension(path)) &&
                   Path.GetExtension(Path.GetFileNameWithoutExtension(path)).IsNotNullOrWhiteSpace();
        }
    }
}
