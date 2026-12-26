using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles
{
    public interface IDownloadedGameImportService
    {
        List<ImportResult> ProcessRootFolder(DirectoryInfo directoryInfo);
        List<ImportResult> ProcessPath(string path, ImportMode importMode = ImportMode.Auto, Game game = null, DownloadClientItem downloadClientItem = null);
        bool ShouldDeleteFolder(DirectoryInfo directoryInfo, Game game);
    }

    public class DownloadedGameImportService : IDownloadedGameImportService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskScanService _diskScanService;
        private readonly IGameService _gameService;
        private readonly IParsingService _parsingService;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IImportApprovedGame _importApprovedGame;
        private readonly IReleaseSafetyCheck _releaseSafetyCheck;
        private readonly IRuntimeInfo _runtimeInfo;
        private readonly IHistoryService _historyService;
        private readonly Logger _logger;

        public DownloadedGameImportService(IDiskProvider diskProvider,
                                               IDiskScanService diskScanService,
                                               IGameService gameService,
                                               IParsingService parsingService,
                                               IMakeImportDecision importDecisionMaker,
                                               IImportApprovedGame importApprovedGame,
                                               IReleaseSafetyCheck releaseSafetyCheck,
                                               IRuntimeInfo runtimeInfo,
                                               IHistoryService historyService,
                                               Logger logger)
        {
            _diskProvider = diskProvider;
            _diskScanService = diskScanService;
            _gameService = gameService;
            _parsingService = parsingService;
            _importDecisionMaker = importDecisionMaker;
            _importApprovedGame = importApprovedGame;
            _releaseSafetyCheck = releaseSafetyCheck;
            _runtimeInfo = runtimeInfo;
            _historyService = historyService;
            _logger = logger;
        }

        public List<ImportResult> ProcessRootFolder(DirectoryInfo directoryInfo)
        {
            var results = new List<ImportResult>();

            foreach (var subFolder in _diskProvider.GetDirectories(directoryInfo.FullName))
            {
                var folderResults = ProcessFolder(new DirectoryInfo(subFolder), ImportMode.Auto, null);
                results.AddRange(folderResults);
            }

            foreach (var videoFile in _diskScanService.GetVideoFiles(directoryInfo.FullName, false))
            {
                var fileResults = ProcessFile(new FileInfo(videoFile), ImportMode.Auto, null);
                results.AddRange(fileResults);
            }

            return results;
        }

        public List<ImportResult> ProcessPath(string path, ImportMode importMode = ImportMode.Auto, Game game = null, DownloadClientItem downloadClientItem = null)
        {
            _logger.Debug("Processing path: {0}", path);

            if (_diskProvider.FolderExists(path))
            {
                var directoryInfo = new DirectoryInfo(path);

                if (game == null)
                {
                    return ProcessFolder(directoryInfo, importMode, downloadClientItem);
                }

                return ProcessFolder(directoryInfo, importMode, game, downloadClientItem);
            }

            if (_diskProvider.FileExists(path))
            {
                var fileInfo = new FileInfo(path);

                if (game == null)
                {
                    return ProcessFile(fileInfo, importMode, downloadClientItem);
                }

                return ProcessFile(fileInfo, importMode, game, downloadClientItem);
            }

            LogInaccessiblePathError(path);
            return new List<ImportResult>();
        }

        public bool ShouldDeleteFolder(DirectoryInfo directoryInfo, Game game)
        {
            try
            {
                var files = _diskProvider.GetFiles(directoryInfo.FullName, true).ToList();

                if (ConsolePackages.HasFilesToKeep(game, directoryInfo.FullName, files))
                {
                    _logger.Info("Keeping {0}: it holds backports or licence files that were not imported", directoryInfo.FullName);
                    return false;
                }

                var videoFiles = _diskScanService.GetVideoFiles(directoryInfo.FullName);
                var rarFiles = files.Where(f =>
                    Path.GetExtension(f).Equals(".rar",
                        StringComparison.OrdinalIgnoreCase));

                foreach (var videoFile in videoFiles)
                {
                    var gameParseResult =
                        Parser.Parser.ParseGameTitle(Path.GetFileName(videoFile));

                    if (gameParseResult == null)
                    {
                        _logger.Warn("Unable to parse file on import: [{0}]", videoFile);
                        return false;
                    }

                    // All game files are treated as non-samples
                    _logger.Warn("Non-sample file detected: [{0}]", videoFile);
                    return false;
                }

                if (rarFiles.Any(f => _diskProvider.GetFileSize(f) > 10.Megabytes()))
                {
                    _logger.Warn("RAR file detected, will require manual cleanup");
                    return false;
                }

                return true;
            }
            catch (DirectoryNotFoundException e)
            {
                _logger.Debug(e, "Folder {0} has already been removed", directoryInfo.FullName);
                return false;
            }
            catch (Exception e)
            {
                _logger.Debug(e, "Unable to determine whether folder {0} should be removed", directoryInfo.FullName);
                return false;
            }
        }

        private List<ImportResult> ProcessFolder(DirectoryInfo directoryInfo, ImportMode importMode, DownloadClientItem downloadClientItem)
        {
            var cleanedUpName = GetCleanedUpFolderName(directoryInfo.Name);
            Game game;

            try
            {
                game = _parsingService.GetGame(cleanedUpName);
            }
            catch (MultipleGamesFoundException e)
            {
                _logger.Warn(e, "Unable to match folder {0} to a single game", cleanedUpName);

                return new List<ImportResult>
                       {
                           UnknownGameResult(string.Format("Found multiple games matching folder: {0}", string.Join(", ", e.Games)))
                       };
            }

            if (game == null)
            {
                _logger.Debug("Unknown Game {0}", cleanedUpName);

                return new List<ImportResult>
                       {
                           UnknownGameResult("Unknown Game")
                       };
            }

            return ProcessFolder(directoryInfo, importMode, game, downloadClientItem);
        }

        private List<ImportResult> ProcessFolder(DirectoryInfo directoryInfo, ImportMode importMode, Game game, DownloadClientItem downloadClientItem)
        {
            if (_gameService.GamePathExists(directoryInfo.FullName))
            {
                _logger.Warn("Unable to process folder that is mapped to an existing game");
                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.GameFolder, "Import path is mapped to a game folder")
                };
            }

            var cleanedUpName = GetCleanedUpFolderName(directoryInfo.Name);
            var historyItems = _historyService.FindByDownloadId(downloadClientItem?.DownloadId ?? "");
            var firstHistoryItem = historyItems?.OrderByDescending(h => h.Date).FirstOrDefault();
            var folderInfo = Parser.Parser.ParseGameTitle(cleanedUpName);

            if (folderInfo != null)
            {
                _logger.Debug("{0} folder quality: {1}", cleanedUpName, folderInfo.Quality);
            }

            var structureRejection = _releaseSafetyCheck.CheckStructure(directoryInfo.FullName, folderInfo?.ReleaseGroup, cleanedUpName);

            if (structureRejection != null)
            {
                return new List<ImportResult>
                {
                    RejectionResult(structureRejection.Reason, structureRejection.Message)
                };
            }

            var importUnits = GetImportUnits(directoryInfo.FullName, game);

            var decisions = SplitPackageArchives(_importDecisionMaker.GetImportDecisions(importUnits, game, downloadClientItem, folderInfo, true, false), downloadClientItem);

            // Only run virus scan if there are approved imports (avoid scanning on every check for rejected items)
            if (decisions.Any(d => d.Approved))
            {
                var virusRejection = _releaseSafetyCheck.ScanForViruses(directoryInfo.FullName, cleanedUpName);

                if (virusRejection != null)
                {
                    return new List<ImportResult>
                    {
                        RejectionResult(virusRejection.Reason, virusRejection.Message)
                    };
                }
            }

            var importResults = _importApprovedGame.Import(decisions, true, downloadClientItem, importMode);

            if (importMode == ImportMode.Auto)
            {
                importMode = (downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy;
            }

            if (importMode == ImportMode.Move &&
                importResults.Any(i => i.Result == ImportResultType.Imported) &&
                ShouldDeleteFolder(directoryInfo, game))
            {
                _logger.Debug("Deleting folder after importing valid files");

                try
                {
                    _diskProvider.DeleteFolder(directoryInfo.FullName, true);
                }
                catch (IOException e)
                {
                    _logger.Debug(e, "Unable to delete folder after importing: {0}", e.Message);
                }
            }
            else if (importResults.Empty())
            {
                importResults.AddIfNotNull(CheckEmptyResultForIssue(directoryInfo.FullName));
            }

            return importResults;
        }

        /// <summary>
        /// What a release folder is imported as. For games the folder is normally
        /// one unit, the folder path standing for the game, and that stays so for
        /// PC releases (an installer tree, archives included, is the game).
        ///
        /// A console plays no archive, and a console release folder holding
        /// archives (a BlueRoms torrent is .7z files next to a
        /// .pad filler folder, an html page, metadata.json and imgs/) is a
        /// wrapper around game files. Imported whole, the .7z files and that
        /// litter would land in the game folder. So it is imported the way a
        /// folder of loose files is: each game file and each archive on its own,
        /// archives are extracted by the decision peek and the mover, and
        /// everything else stays in the download folder.
        ///
        /// A PlayStation package release holding DLC, updates or backports is
        /// split the same way, one unit per package (<see cref="ConsolePackages"/>).
        ///
        /// Any other console folder with no archive keeps being one unit:
        /// folder-shaped console releases (a disc dump with its sidecars) are not
        /// touched.
        /// </summary>
        private List<string> GetImportUnits(string folderPath, Game game)
        {
            if (!ArchiveImportRules.ArchivesAreGameContent(game))
            {
                // The first volume of a multi-volume set stands for the set, the
                // other volumes are not units. Hidden folders and extras are the
                // scan's own litter filter, and a proof or sample archive is never
                // the game.
                var files = _diskScanService.FilterPaths(folderPath, _diskScanService.GetVideoFiles(folderPath));
                var packageUnits = ConsolePackages.GetUnits(game, folderPath, files);

                if (packageUnits != null)
                {
                    _logger.Debug("Importing the packages of release folder {0} one by one: {1}", folderPath, string.Join(", ", packageUnits.Select(Path.GetFileName)));

                    return packageUnits;
                }

                var units = files
                    .Where(f => !GameArchiveFiles.IsInReleaseExtraFolder(folderPath, f))
                    .ToList();

                if (units.Any(GameArchiveFiles.IsArchiveFile))
                {
                    _logger.Debug("Importing the game files and archives of release folder {0} one by one: {1}", folderPath, string.Join(", ", units.Select(Path.GetFileName)));

                    return units;
                }
            }

            _logger.Debug("Importing game folder: {0}", folderPath);

            return new List<string> { folderPath };
        }

        private List<ImportResult> ProcessFile(FileInfo fileInfo, ImportMode importMode, DownloadClientItem downloadClientItem)
        {
            Game game;

            try
            {
                game = _parsingService.GetGame(Path.GetFileNameWithoutExtension(fileInfo.Name));
            }
            catch (MultipleGamesFoundException e)
            {
                _logger.Warn(e, "Unable to match file {0} to a single game", fileInfo.Name);

                return new List<ImportResult>
                       {
                           UnknownGameResult(string.Format("Found multiple games matching file: {0}", string.Join(", ", e.Games)), fileInfo.FullName)
                       };
            }

            if (game == null)
            {
                _logger.Debug("Unknown Game for file: {0}", fileInfo.Name);

                return new List<ImportResult>
                       {
                           UnknownGameResult(string.Format("Unknown Game for file: {0}", fileInfo.Name), fileInfo.FullName)
                       };
            }

            return ProcessFile(fileInfo, importMode, game, downloadClientItem);
        }

        private List<ImportResult> ProcessFile(FileInfo fileInfo, ImportMode importMode, Game game, DownloadClientItem downloadClientItem)
        {
            if (Path.GetFileNameWithoutExtension(fileInfo.Name).StartsWith("._"))
            {
                _logger.Debug("[{0}] starts with '._', skipping", fileInfo.FullName);

                return new List<ImportResult>
                       {
                           new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName }, new ImportRejection(ImportRejectionReason.InvalidFilePath, "Invalid game file, filename starts with '._'")), "Invalid game file, filename starts with '._'")
                       };
            }

            var extension = Path.GetExtension(fileInfo.Name);

            if (FileExtensions.DangerousExtensions.Contains(extension))
            {
                return new List<ImportResult>
                {
                    new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName },
                            new ImportRejection(ImportRejectionReason.DangerousFile, $"Caution: Found potentially dangerous file with extension: {extension}")),
                        $"Caution: Found potentially dangerous file with extension: {extension}")
                };
            }

            if (FileExtensions.ExecutableExtensions.Contains(extension))
            {
                return new List<ImportResult>
                {
                    new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName },
                            new ImportRejection(ImportRejectionReason.ExecutableFile, $"Caution: Found executable file with extension: '{extension}'")),
                        $"Caution: Found executable file with extension: '{extension}'")
                };
            }

            if (!MediaFileExtensions.IsGameFileExtension(extension))
            {
                _logger.Debug("[{0}] has an unsupported extension: '{1}'", fileInfo.FullName, extension);

                return new List<ImportResult>
                       {
                           new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName },
                               new ImportRejection(ImportRejectionReason.UnsupportedExtension, $"Invalid game file, unsupported extension: '{extension}'")),
                               $"Invalid game file, unsupported extension: '{extension}'")
                       };
            }

            if (downloadClientItem == null)
            {
                if (_diskProvider.IsFileLocked(fileInfo.FullName))
                {
                    return new List<ImportResult>
                           {
                               FileIsLockedResult(fileInfo.FullName)
                           };
                }
            }

            var decisions = SplitPackageArchives(_importDecisionMaker.GetImportDecisions(new List<string>() { fileInfo.FullName }, game, downloadClientItem, null, true, false), downloadClientItem);

            return _importApprovedGame.Import(decisions, true, downloadClientItem, importMode);
        }

        // An archive of packages was judged as one unit; each package is judged
        // again on its own before it is imported.
        private List<ImportDecision> SplitPackageArchives(List<ImportDecision> decisions, DownloadClientItem downloadClientItem)
        {
            return decisions.SelectMany(decision => PackageArchiveSplit.Split(decision.LocalGame) is { } units
                                ? units.Select(unit => _importDecisionMaker.GetDecision(unit, downloadClientItem))
                                : new[] { decision })
                            .ToList();
        }

        private string GetCleanedUpFolderName(string folder)
        {
            folder = folder.Replace("_UNPACK_", "")
                           .Replace("_FAILED_", "");

            return folder;
        }

        private ImportResult FileIsLockedResult(string videoFile)
        {
            _logger.Debug("[{0}] is currently locked by another process, skipping", videoFile);
            return new ImportResult(new ImportDecision(new LocalGame { Path = videoFile }, new ImportRejection(ImportRejectionReason.FileLocked, "Locked file, try again later")), "Locked file, try again later");
        }

        private ImportResult UnknownGameResult(string message, string videoFile = null)
        {
            var localGame = videoFile == null ? null : new LocalGame { Path = videoFile };

            return new ImportResult(new ImportDecision(localGame, new ImportRejection(ImportRejectionReason.UnknownGame, "Unknown Game")), message);
        }

        private ImportResult RejectionResult(ImportRejectionReason reason, string message)
        {
            return new ImportResult(new ImportDecision(null, new ImportRejection(reason, message)), message);
        }

        private ImportResult CheckEmptyResultForIssue(string folder)
        {
            var files = _diskProvider.GetFiles(folder, true);

            // Executables (.exe, .bat, .sh, .dll) are expected in game downloads — don't reject them.
            // Only flag truly dangerous files (.lnk, .scr, .vbs, etc.) and archives that need extraction.

            if (files.Any(file => FileExtensions.DangerousExtensions.Contains(Path.GetExtension(file))))
            {
                return RejectionResult(ImportRejectionReason.DangerousFile, "Caution: Found potentially dangerous file");
            }

            if (files.Any(file => FileExtensions.ArchiveExtensions.Contains(Path.GetExtension(file))))
            {
                return RejectionResult(ImportRejectionReason.ArchiveFile, "Found archive file, might need to be extracted");
            }

            return null;
        }

        private void LogInaccessiblePathError(string path)
        {
            if (_runtimeInfo.IsWindowsService)
            {
                var mounts = _diskProvider.GetMounts();
                var mount = mounts.FirstOrDefault(m => m.RootDirectory == Path.GetPathRoot(path));

                if (mount == null)
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Gamarr: {0}. Unable to find a volume mounted for the path. If you're using a mapped network drive see the FAQ for more info", path);
                    return;
                }

                if (mount.DriveType == DriveType.Network)
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Gamarr: {0}. It's recommended to avoid mapped network drives when running as a Windows service. See the FAQ for more info", path);
                    return;
                }
            }

            if (OsInfo.IsWindows)
            {
                if (path.StartsWith(@"\\"))
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Gamarr: {0}. Ensure the user running Gamarr has access to the network share", path);
                    return;
                }
            }

            _logger.Error("Import failed, path does not exist or is not accessible by Gamarr: {0}. Ensure the path exists and the user running Gamarr has the correct permissions to access this file/folder", path);
        }
    }
}
