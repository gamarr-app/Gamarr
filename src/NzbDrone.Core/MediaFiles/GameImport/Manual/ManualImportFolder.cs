using System.Collections.Generic;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    /// <summary>
    /// What a folder picked for manual import is listed as, when that is not
    /// simply its files.
    /// </summary>
    internal sealed class ManualImportFolder
    {
        private readonly string _baseFolder;
        private readonly bool _isSingleItem;

        public ManualImportFolder(IDiskScanService diskScanService, Game game, string baseFolder, bool sceneSource, string downloadId)
        {
            _baseFolder = baseFolder;

            // External folders (an installed/extracted game the user points at)
            // import as one folder unit. Download-client folders keep per-file
            // candidates: a completed download can contain several releases,
            // and FilterExistingFiles operates on file paths.
            // A package release with add-ons is listed package by package.
            var packageUnits = ConsolePackages.AppliesTo(game)
                ? ConsolePackages.GetUnits(game, baseFolder, diskScanService.FilterPaths(baseFolder, diskScanService.GetVideoFiles(baseFolder)))
                : null;

            _isSingleItem = packageUnits == null && sceneSource && downloadId.IsNullOrWhiteSpace();
            Units = packageUnits ?? (_isSingleItem ? new List<string> { baseFolder } : null);
        }

        // Null when the folder's files are listed one by one.
        public List<string> Units { get; }

        public void ApplyFolderVersion(IDiskProvider diskProvider, List<ImportDecision> decisions)
        {
            if (!_isSingleItem)
            {
                return;
            }

            foreach (var decision in decisions)
            {
                decision.LocalGame.FileGameInfo ??= new ParsedGameInfo();

                // The version parsed from the folder's own name wins; a scan
                // of the files inside is only a fallback (a stray patch
                // installer must not override the release's version).
                if (decision.LocalGame.FileGameInfo.GameVersion?.HasValue != true)
                {
                    decision.LocalGame.FileGameInfo.GameVersion = ManualImportVersion.GetFolderVersion(diskProvider, _baseFolder) ?? decision.LocalGame.FileGameInfo.GameVersion;
                }
            }
        }
    }
}
