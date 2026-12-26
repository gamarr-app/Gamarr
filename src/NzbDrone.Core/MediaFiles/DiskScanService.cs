using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.MediaFiles
{
    public interface IDiskScanService
    {
        void Scan(Game game);
        string[] GetVideoFiles(string path, bool allDirectories = true);
        string[] GetNonVideoFiles(string path, bool allDirectories = true);
        List<string> FilterPaths(string basePath, IEnumerable<string> paths, bool filterExtras = true);
    }

    public class DiskScanService :
        IDiskScanService,
        IExecute<RescanGameCommand>
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IImportApprovedGame _importApprovedGames;
        private readonly IConfigService _configService;
        private readonly IGameService _gameService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMediaFileTableCleanupService _mediaFileTableCleanupService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IGameFolderReconciler _gameFolderReconciler;
        private readonly IIgnoredExtensionService _ignoredExtensionService;
        private readonly Logger _logger;

        // Adding a game, refreshing it and rescanning it each scan its folder, and
        // those commands can run at the same time. Two scans that both read the
        // records before either had written one would track every file twice.
        private readonly ConcurrentDictionary<int, object> _scanLocks = new ConcurrentDictionary<int, object>();

        public DiskScanService(IDiskProvider diskProvider,
                               IMakeImportDecision importDecisionMaker,
                               IImportApprovedGame importApprovedGames,
                               IConfigService configService,
                               IGameService gameService,
                               IMediaFileService mediaFileService,
                               IMediaFileTableCleanupService mediaFileTableCleanupService,
                               IRootFolderService rootFolderService,
                               IEventAggregator eventAggregator,
                               IGameFolderReconciler gameFolderReconciler,
                               IIgnoredExtensionService ignoredExtensionService,
                               Logger logger)
        {
            _diskProvider = diskProvider;
            _importDecisionMaker = importDecisionMaker;
            _importApprovedGames = importApprovedGames;
            _configService = configService;
            _gameService = gameService;
            _mediaFileService = mediaFileService;
            _mediaFileTableCleanupService = mediaFileTableCleanupService;
            _rootFolderService = rootFolderService;
            _eventAggregator = eventAggregator;
            _gameFolderReconciler = gameFolderReconciler;
            _ignoredExtensionService = ignoredExtensionService;
            _logger = logger;
        }

        // "extras" and "other" cover bonus-content folders in GOG-style installers,
        // sample folders come with scene releases, and extrafanart is the Kodi
        // artwork-dump convention. The movie-era patterns (trailers, deleted
        // scenes, featurettes, "-scene." file suffixes) are gone — a game file
        // like cut-scene.pak must not be skipped.
        private static readonly Regex ExcludedExtrasSubFolderRegex = new Regex(@"(?:\\|\/|^)(?:extras|extrafanart|other|sample[s]?)(?:\\|\/)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedSubFoldersRegex = new Regex(@"(?:\\|\/|^)(?:@eadir|\.@__thumb|plex versions|\.[^\\/]+)(?:\\|\/)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedFilesRegex = new Regex(@"^\.(_|unmanic|DS_Store$)|^Thumbs\.db$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public void Scan(Game game)
        {
            lock (_scanLocks.GetOrAdd(game.Id, _ => new object()))
            {
                ScanFolder(game);
            }
        }

        private void ScanFolder(Game game)
        {
            var rootFolder = _rootFolderService.GetBestRootFolderPath(game.Path);

            var gameFolderExists = _diskProvider.FolderExists(game.Path);

            if (!gameFolderExists)
            {
                if (!_diskProvider.FolderExists(rootFolder))
                {
                    _logger.Warn("Game's root folder ({0}) doesn't exist.", rootFolder);
                    _eventAggregator.PublishEvent(new GameScanSkippedEvent(game, GameScanSkippedReason.RootFolderDoesNotExist));
                    return;
                }

                if (_diskProvider.FolderEmpty(rootFolder))
                {
                    _logger.Warn("Game's root folder ({0}) is empty. Rescan will not update games as a failsafe.", rootFolder);
                    _eventAggregator.PublishEvent(new GameScanSkippedEvent(game, GameScanSkippedReason.RootFolderIsEmpty));
                    return;
                }
            }

            _logger.ProgressInfo("Scanning disk for {0}", game.Title);

            if (!gameFolderExists)
            {
                if (_configService.CreateEmptyGameFolders)
                {
                    if (_configService.DeleteEmptyFolders)
                    {
                        _logger.Debug("Not creating missing game folder: {0} because delete empty game folders is enabled", game.Path);
                    }
                    else
                    {
                        _logger.Debug("Creating missing game folder: {0}", game.Path);

                        _diskProvider.CreateFolder(game.Path);
                        SetPermissions(game.Path);
                    }
                }
                else
                {
                    _logger.Debug("Game's folder doesn't exist: {0}", game.Path);
                }

                CleanMediaFiles(game, new List<string>());
                CompletedScanning(game, new List<string>());

                return;
            }

            // Radarr imports the files it finds here. A game folder is instead
            // reconciled with its records: what is on disk is tracked, never moved
            // by the naming format.
            _gameFolderReconciler.Reconcile(game, () => FilterPaths(game.Path, GetVideoFiles(game.Path)));

            RemoveEmptyGameFolder(game.Path);

            var possibleExtraFiles = new List<string>();

            if (_diskProvider.FolderExists(game.Path))
            {
                var extraFiles = GetNonVideoFiles(game.Path);
                possibleExtraFiles = FilterPaths(game.Path, extraFiles);
            }

            CompletedScanning(game, possibleExtraFiles);
        }

        private void CleanMediaFiles(Game game, List<string> mediaFileList)
        {
            _logger.Debug("{0} Cleaning up media files in DB", game);
            _mediaFileTableCleanupService.Clean(game, mediaFileList);
        }

        private void CompletedScanning(Game game, List<string> possibleExtraFiles)
        {
            _logger.Info("Completed scanning disk for {0}", game.Title);
            _eventAggregator.PublishEvent(new GameScannedEvent(game, possibleExtraFiles));
        }

        // A folder that is not there holds no files. A game that was just added
        // has no folder until something is imported into it, and a folder can
        // vanish between the caller's check and the enumeration; either one used
        // to surface as a DirectoryNotFoundException from the enumerator (a 500
        // from the manual import listing).
        private List<string> GetFilesOnDisk(string path, bool allDirectories)
        {
            try
            {
                return _diskProvider.GetFiles(path, allDirectories).ToList();
            }
            catch (DirectoryNotFoundException)
            {
                _logger.Debug("Folder '{0}' does not exist, treating it as empty", CleanseLogMessage.SanitizeLogParam(path));

                return new List<string>();
            }
        }

        public string[] GetVideoFiles(string path, bool allDirectories = true)
        {
            _logger.Debug("Scanning '{0}' for game files", CleanseLogMessage.SanitizeLogParam(path));

            var filesOnDisk = GetFilesOnDisk(path, allDirectories);

            // The later volumes of a multi-volume archive are fragments of the
            // set the first volume stands for, never game files of their own.
            var fragments = ArchiveVolumes.GetNonFirstVolumes(filesOnDisk);

            var mediaFileList = filesOnDisk.Where(file => MediaFileExtensions.IsGameFileExtension(Path.GetExtension(file)) && !fragments.Contains(file) && !_ignoredExtensionService.IsIgnored(file))
                                           .ToList();

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, CleanseLogMessage.SanitizeLogParam(path));
            _logger.Debug("{0} game files were found in {1}", mediaFileList.Count, CleanseLogMessage.SanitizeLogParam(path));

            return mediaFileList.ToArray();
        }

        public string[] GetNonVideoFiles(string path, bool allDirectories = true)
        {
            _logger.Debug("Scanning '{0}' for non-game files", CleanseLogMessage.SanitizeLogParam(path));

            var filesOnDisk = GetFilesOnDisk(path, allDirectories);

            // Fragments of a multi-volume archive are not extras either.
            var fragments = ArchiveVolumes.GetNonFirstVolumes(filesOnDisk);

            var mediaFileList = filesOnDisk.Where(file => !MediaFileExtensions.IsGameFileExtension(Path.GetExtension(file)) && !fragments.Contains(file) && !_ignoredExtensionService.IsIgnored(file))
                                           .ToList();

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, CleanseLogMessage.SanitizeLogParam(path));
            _logger.Debug("{0} non-game files were found in {1}", mediaFileList.Count, CleanseLogMessage.SanitizeLogParam(path));

            return mediaFileList.ToArray();
        }

        public List<string> FilterPaths(string basePath, IEnumerable<string> paths, bool filterExtras = true)
        {
            return paths.Where(path => !IsExcludedPath(basePath, path, filterExtras)).ToList();
        }

        /// <summary>
        /// Whether a file under <paramref name="basePath"/> is release or system
        /// litter and never part of a game: hidden folders (.pad), ._ / .DS_Store /
        /// Thumbs.db files and, unless <paramref name="filterExtras"/> is off,
        /// extras/other/sample folders. Static so everything that has to agree on
        /// what a release folder really holds asks the same rule.
        /// </summary>
        public static bool IsExcludedPath(string basePath, string path, bool filterExtras = true)
        {
            var relativePath = basePath.GetRelativePath(path);

            return ExcludedSubFoldersRegex.IsMatch(relativePath) ||
                   ExcludedFilesRegex.IsMatch(Path.GetFileName(path)) ||
                   (filterExtras && ExcludedExtrasSubFolderRegex.IsMatch(relativePath));
        }

        private void SetPermissions(string path)
        {
            if (!_configService.SetPermissionsLinux)
            {
                return;
            }

            try
            {
                _diskProvider.SetPermissions(path, _configService.ChmodFolder, _configService.ChownGroup);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to apply permissions to: " + path);
                _logger.Debug(ex, ex.Message);
            }
        }

        private void RemoveEmptyGameFolder(string path)
        {
            if (_configService.DeleteEmptyFolders)
            {
                _diskProvider.RemoveEmptySubfolders(path);

                if (_diskProvider.FolderEmpty(path))
                {
                    _diskProvider.DeleteFolder(path, true);
                }
            }
        }

        public void Execute(RescanGameCommand message)
        {
            if (message.GameId.HasValue)
            {
                // Find, not Get: the game can be deleted between this command
                // being queued and executed.
                var game = _gameService.FindGame(message.GameId.Value);

                if (game == null)
                {
                    _logger.Debug("Game with ID {0} no longer exists, skipping rescan", message.GameId.Value);
                    return;
                }

                Scan(game);
            }
            else
            {
                var allGames = _gameService.GetAllGames();

                foreach (var game in allGames)
                {
                    Scan(game);
                }
            }
        }
    }
}
