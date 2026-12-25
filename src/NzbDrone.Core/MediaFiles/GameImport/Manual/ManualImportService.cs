using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Exceptions;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    public interface IManualImportService
    {
        List<ManualImportItem> GetMediaFiles(int gameId);
        List<ManualImportItem> GetMediaFiles(string path, string downloadId, int? gameId, bool filterExistingFiles);
        ManualImportItem ReprocessItem(string path, string downloadId, int gameId, string releaseGroup, string version, QualityModel quality, List<Language> languages, int indexerFlags);
    }

    public class ManualImportService : IExecute<ManualImportCommand>, IManualImportService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IParsingService _parsingService;
        private readonly IDiskScanService _diskScanService;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IGameService _gameService;
        private readonly IImportApprovedGame _importApprovedGame;
        private readonly IAggregationService _aggregationService;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly IDownloadedGameImportService _downloadedGameImportService;
        private readonly IMediaFileService _mediaFileService;
        private readonly ICustomFormatCalculationService _formatCalculator;
        private readonly IIgnoredExtensionService _ignoredExtensionService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public ManualImportService(IDiskProvider diskProvider,
                                   IParsingService parsingService,
                                   IDiskScanService diskScanService,
                                   IMakeImportDecision importDecisionMaker,
                                   IGameService gameService,
                                   IAggregationService aggregationService,
                                   IImportApprovedGame importApprovedGame,
                                   ITrackedDownloadService trackedDownloadService,
                                   IDownloadedGameImportService downloadedGameImportService,
                                   IMediaFileService mediaFileService,
                                   ICustomFormatCalculationService formatCalculator,
                                   IIgnoredExtensionService ignoredExtensionService,
                                   IEventAggregator eventAggregator,
                                   Logger logger)
        {
            _diskProvider = diskProvider;
            _parsingService = parsingService;
            _diskScanService = diskScanService;
            _importDecisionMaker = importDecisionMaker;
            _gameService = gameService;
            _aggregationService = aggregationService;
            _importApprovedGame = importApprovedGame;
            _trackedDownloadService = trackedDownloadService;
            _downloadedGameImportService = downloadedGameImportService;
            _mediaFileService = mediaFileService;
            _formatCalculator = formatCalculator;
            _ignoredExtensionService = ignoredExtensionService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public List<ManualImportItem> GetMediaFiles(int gameId)
        {
            var game = _gameService.GetGame(gameId);
            var directoryInfo = new DirectoryInfo(game.Path);
            var gameFiles = _mediaFileService.GetFilesByGame(gameId);

            var items = gameFiles.Select(gameFile => MapItem(gameFile, game, directoryInfo.Name)).ToList();

            // A game that was just added has no folder yet; it has no loose files
            // either, so list only what is tracked instead of failing the request.
            var mediaFiles = _diskProvider.FolderExists(game.Path)
                ? _diskScanService.FilterPaths(game.Path, _diskScanService.GetVideoFiles(game.Path)).ToList()
                : new List<string>();
            var unmappedFiles = MediaFileService.FilterExistingFiles(mediaFiles, gameFiles, game);

            items.AddRange(unmappedFiles.Select(file =>
                new ManualImportItem
                {
                    Path = Path.Combine(game.Path, file),
                    FolderName = directoryInfo.Name,
                    RelativePath = game.Path.GetRelativePath(file),
                    Name = Path.GetFileNameWithoutExtension(file),
                    Game = game,
                    ReleaseGroup = string.Empty,
                    Quality = new QualityModel(Quality.Unknown),
                    Languages = new List<Language> { Language.Unknown },
                    Size = _diskProvider.GetFileSize(file),
                    Rejections = Enumerable.Empty<ImportRejection>()
                }));

            return items;
        }

        public List<ManualImportItem> GetMediaFiles(string path, string downloadId, int? gameId, bool filterExistingFiles)
        {
            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);

                if (trackedDownload == null)
                {
                    return new List<ManualImportItem>();
                }

                // ImportItem is only populated once CompletedDownloadService has tried to import
                // this download. A manual import can run before that ever happens, so fall back to
                // the download client's own item, which ImportItem is derived from anyway.
                path = (trackedDownload.ImportItem ?? trackedDownload.DownloadItem).OutputPath.FullPath;
            }

            if (!_diskProvider.FolderExists(path))
            {
                if (!_diskProvider.FileExists(path))
                {
                    return new List<ManualImportItem>();
                }

                var rootFolder = Path.GetDirectoryName(path);
                return new List<ManualImportItem> { ProcessFile(rootFolder, rootFolder, path, downloadId) };
            }

            return ProcessFolder(path, path, downloadId, gameId, filterExistingFiles);
        }

        public ManualImportItem ReprocessItem(string path, string downloadId, int gameId, string releaseGroup, string version, QualityModel quality, List<Language> languages, int indexerFlags)
        {
            var rootFolder = Path.GetDirectoryName(path);
            var game = _gameService.GetGame(gameId);

            var languageParse = LanguageParser.ParseLanguages(path);

            if (languageParse.Count <= 1 && languageParse.First() == Language.Unknown && game != null)
            {
                languageParse = new List<Language> { game.GameMetadata.Value.OriginalLanguage };
                _logger.Debug("Language couldn't be parsed from release, fallback to game original language: {0}", game.GameMetadata.Value.OriginalLanguage.Name);
            }

            var downloadClientItem = GetTrackedDownload(downloadId)?.DownloadItem;
            var finalReleaseGroup = releaseGroup.IsNullOrWhiteSpace()
                ? ReleaseGroupParser.ParseReleaseGroup(path)
                : releaseGroup;
            var finalQuality = (quality?.Quality ?? Quality.Unknown) == Quality.Unknown ? QualityParser.ParseQuality(path) : quality;
            var finalVersion = ParseManualVersion(version, path);
            var finalLanguages =
                languages?.Count <= 1 && (languages?.SingleOrDefault() ?? Language.Unknown) == Language.Unknown
                    ? languageParse
                    : languages;

            var localGame = new LocalGame();
            localGame.Game = game;
            localGame.FileGameInfo = Parser.Parser.ParseGamePath(path) ?? new ParsedGameInfo();
            localGame.FileGameInfo.GameVersion = finalVersion ?? localGame.FileGameInfo.GameVersion;
            localGame.DownloadClientGameInfo = downloadClientItem == null ? null : Parser.Parser.ParseGameTitle(downloadClientItem.Title);
            localGame.DownloadItem = downloadClientItem;
            localGame.Path = path;
            localGame.SceneSource = SceneSource(game, rootFolder);
            localGame.ExistingFile = game.Path.IsParentPath(path);
            localGame.Size = GetItemSize(path);
            localGame.ReleaseGroup = finalReleaseGroup;
            localGame.Languages = finalLanguages;
            localGame.Quality = finalQuality;
            localGame.IndexerFlags = (IndexerFlags)indexerFlags;

            // ReprocessItem calls the public 2-arg GetDecision, which skips the
            // private decision path where the archive peek lives — so it has to be
            // done here, before the custom formats and the size are consumed.
            _importDecisionMaker.InspectArchive(localGame);

            localGame.CustomFormats = _formatCalculator.ParseCustomFormat(localGame);
            localGame.CustomFormatScore = localGame.Game?.QualityProfile?.CalculateCustomFormatScore(localGame.CustomFormats) ?? 0;

            // Augment game file so imported files have all additional information an automatic import would
            localGame = _aggregationService.Augment(localGame, downloadClientItem);

            // Reapply the user-chosen values.
            localGame.Game = game;
            localGame.ReleaseGroup = finalReleaseGroup;
            localGame.Quality = finalQuality;
            localGame.Languages = finalLanguages;
            localGame.IndexerFlags = (IndexerFlags)indexerFlags;
            localGame.FileGameInfo.GameVersion = finalVersion ?? localGame.FileGameInfo.GameVersion;

            return MapItem(_importDecisionMaker.GetDecision(localGame, downloadClientItem), rootFolder, downloadId, null);
        }

        private List<ManualImportItem> ProcessFolder(string rootFolder, string baseFolder, string downloadId, int? gameId, bool filterExistingFiles)
        {
            DownloadClientItem downloadClientItem = null;
            Game game = null;

            var directoryInfo = new DirectoryInfo(baseFolder);

            if (gameId.HasValue)
            {
                game = _gameService.GetGame(gameId.Value);
            }
            else
            {
                try
                {
                    game = _parsingService.GetGame(directoryInfo.Name);
                }
                catch (MultipleGamesFoundException e)
                {
                    _logger.Warn(e, "Unable to match game by title");
                }

                game ??= _gameService.FindByTitle(directoryInfo.Name);
            }

            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);
                downloadClientItem = trackedDownload.DownloadItem;

                if (game == null)
                {
                    game = trackedDownload.RemoteGame?.Game;
                }
            }

            if (game == null)
            {
                // Filter paths based on the rootFolder, so files in subfolders that should be ignored are ignored.
                // It will lead to some extra directories being checked for files, but it saves the processing of them and is cleaner than
                // teaching FilterPaths to know whether it's processing a file or a folder and changing it's filtering based on that.
                // If the game is unknown for the directory and there are more than 100 files in the folder don't process the items before returning.
                var files = _diskScanService.FilterPaths(rootFolder, _diskScanService.GetVideoFiles(baseFolder, false));

                if (files.Count > 100)
                {
                    _logger.Warn("Unable to determine game from folder name and found more than 100 files. Skipping parsing");

                    return ProcessDownloadDirectory(rootFolder, files);
                }

                var subfolders = _diskScanService.FilterPaths(rootFolder, _diskProvider.GetDirectories(baseFolder));

                var processedFiles = files.Select(file => ProcessFile(rootFolder, baseFolder, file, downloadId));
                var processedFolders = subfolders.SelectMany(subfolder => ProcessFolder(rootFolder, subfolder, downloadId, null, filterExistingFiles));

                return processedFiles.Concat(processedFolders).Where(i => i != null).ToList();
            }

            var folderInfo = Parser.Parser.ParseGameTitle(directoryInfo.Name);
            var sceneSource = SceneSource(game, baseFolder);

            // External folders (an installed/extracted game the user points at)
            // import as one folder unit. Download-client folders keep per-file
            // candidates: a completed download can contain several releases,
            // and FilterExistingFiles operates on file paths.
            var treatAsSingleItem = sceneSource && downloadId.IsNullOrWhiteSpace();
            var importPaths = treatAsSingleItem
                ? new List<string> { baseFolder }
                : _diskScanService.FilterPaths(rootFolder, _diskScanService.GetVideoFiles(baseFolder).ToList());
            var decisions = _importDecisionMaker.GetImportDecisions(importPaths, game, downloadClientItem, folderInfo, sceneSource, filterExistingFiles);

            if (treatAsSingleItem)
            {
                foreach (var decision in decisions)
                {
                    decision.LocalGame.FileGameInfo ??= new ParsedGameInfo();

                    // The version parsed from the folder's own name wins; a scan
                    // of the files inside is only a fallback (a stray patch
                    // installer must not override the release's version).
                    if (decision.LocalGame.FileGameInfo.GameVersion?.HasValue != true)
                    {
                        decision.LocalGame.FileGameInfo.GameVersion = GetFolderVersion(baseFolder) ?? decision.LocalGame.FileGameInfo.GameVersion;
                    }
                }
            }

            return decisions.Select(decision => MapItem(decision, rootFolder, downloadId, directoryInfo.Name)).ToList();
        }

        private Game TryGetGame(string title)
        {
            try
            {
                return _parsingService.GetGame(title);
            }
            catch (MultipleGamesFoundException e)
            {
                _logger.Warn(e, "Unable to match game by title");

                return null;
            }
        }

        private ManualImportItem ProcessFile(string rootFolder, string baseFolder, string file, string downloadId, Game game = null)
        {
            try
            {
                var trackedDownload = GetTrackedDownload(downloadId);
                var relativeFile = baseFolder.GetRelativePath(file);

                if (game == null)
                {
                    game = TryGetGame(relativeFile.Split('\\', '/')[0]);
                }

                if (game == null)
                {
                    game = TryGetGame(relativeFile);
                }

                if (trackedDownload != null && game == null)
                {
                    game = trackedDownload?.RemoteGame?.Game;
                }

                if (game == null)
                {
                    var relativeParseInfo = Parser.Parser.ParseGamePath(relativeFile);

                    if (relativeParseInfo != null)
                    {
                        game = _gameService.FindByTitle(relativeParseInfo.PrimaryGameTitle, relativeParseInfo.Year);
                    }
                }

                if (game == null)
                {
                    var localGame = new LocalGame();
                    localGame.Path = file;
                    localGame.ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(file);
                    localGame.Quality = QualityParser.ParseQuality(file);
                    localGame.Languages = LanguageParser.ParseLanguages(file);
                    localGame.Size = _diskProvider.GetFileSize(file);

                    return MapItem(new ImportDecision(localGame,
                        new ImportRejection(ImportRejectionReason.UnknownGame, "Unknown Game")),
                        rootFolder,
                        downloadId,
                        null);
                }

                var importDecisions = _importDecisionMaker.GetImportDecisions(new List<string> { file }, game, trackedDownload?.DownloadItem, null, SceneSource(game, baseFolder));

                if (importDecisions.Any())
                {
                    return MapItem(importDecisions.First(), rootFolder, downloadId, null);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to process file: {0}", file);
            }

            return new ManualImportItem
            {
                DownloadId = downloadId,
                Path = file,
                RelativePath = rootFolder.GetRelativePath(file),
                Name = Path.GetFileNameWithoutExtension(file),
                Size = _diskProvider.GetFileSize(file),
                Rejections = new List<ImportRejection>()
            };
        }

        private List<ManualImportItem> ProcessDownloadDirectory(string rootFolder, List<string> videoFiles)
        {
            var items = new List<ManualImportItem>();

            foreach (var file in videoFiles)
            {
                var localGame = new LocalGame();
                localGame.Path = file;
                localGame.Quality = new QualityModel(Quality.Unknown);
                localGame.Languages = new List<Language> { Language.Unknown };
                localGame.ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(file);
                localGame.Size = _diskProvider.GetFileSize(file);

                items.Add(MapItem(new ImportDecision(localGame), rootFolder, null, null));
            }

            return items;
        }

        // A failed import whose cause is the user's own setup rather than a Gamarr
        // bug: a marked environmental exception (root folder gone, recycle bin
        // missing), an existing destination, or a disk the OS refused (read-only,
        // full, permissions). Classified by type and errno, never by message.
        private static bool IsEnvironmentalImportFailure(Exception exception)
        {
            return exception is IEnvironmentalException ||
                   exception is DestinationAlreadyExistsException ||
                   DiskErrors.IsEnvironmental(exception);
        }

        private ImportRejection GetGuardRejection(LocalGame localGame)
        {
            var guards = new IImportDecisionEngineSpecification[]
            {
                new PlatformMismatchSpecification(_logger),
                new NotArchiveSpecification(_logger),
                new NotUnfinishedDownloadSpecification(_diskProvider, _ignoredExtensionService, _logger)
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

        private bool SceneSource(Game game, string folder)
        {
            return !(game.Path.PathEquals(folder) || game.Path.IsParentPath(folder));
        }

        private TrackedDownload GetTrackedDownload(string downloadId)
        {
            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);

                return trackedDownload;
            }

            return null;
        }

        // Manual import items are frequently folders (games import as whole
        // folders); GetFileSize throws FileNotFoundException for a directory.
        private long GetItemSize(string path)
        {
            return _diskProvider.FolderExists(path)
                ? _diskProvider.GetFolderSize(path)
                : _diskProvider.GetFileSize(path);
        }

        private ManualImportItem MapItem(ImportDecision decision, string rootFolder, string downloadId, string folderName)
        {
            var item = new ManualImportItem();

            item.Path = decision.LocalGame.Path;
            item.FolderName = folderName;

            // The item can BE the root folder (games import as whole folders);
            // GetRelativePath throws NotParentException on equal paths.
            item.RelativePath = rootFolder.PathEquals(decision.LocalGame.Path)
                ? Path.GetFileName(decision.LocalGame.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                : rootFolder.GetRelativePath(decision.LocalGame.Path);
            item.Name = Path.GetFileNameWithoutExtension(decision.LocalGame.Path);
            item.DownloadId = downloadId;

            item.Quality = decision.LocalGame.Quality;
            item.Size = GetItemSize(decision.LocalGame.Path);
            item.Languages = decision.LocalGame.Languages;
            item.ReleaseGroup = decision.LocalGame.ReleaseGroup;
            item.Version = GetVersionString(decision.LocalGame);
            item.Rejections = decision.Rejections;
            item.IndexerFlags = (int)decision.LocalGame.IndexerFlags;

            if (decision.LocalGame.Game != null)
            {
                item.Game = decision.LocalGame.Game;

                item.CustomFormats = _formatCalculator.ParseCustomFormat(decision.LocalGame);
                item.CustomFormatScore = item.Game.QualityProfile?.CalculateCustomFormatScore(item.CustomFormats) ?? 0;
            }

            return item;
        }

        private ManualImportItem MapItem(GameFile gameFile, Game game, string folderName)
        {
            // Deliberately differs from Radarr, which stats the disk here: this
            // backs an API GET, so it reports the size persisted at scan/import
            // time. A row whose file or component folder was deleted outside the
            // app would otherwise 500 (FileNotFoundException) until a rescan.
            var item = new ManualImportItem();

            item.Path = gameFile.GetPath(game);
            item.FolderName = folderName;
            item.RelativePath = gameFile.RelativePath;
            item.Name = Path.GetFileNameWithoutExtension(gameFile.Path);
            item.Game = game;
            item.ReleaseGroup = gameFile.ReleaseGroup;
            item.Quality = gameFile.Quality;
            item.Languages = gameFile.Languages;
            item.Version = gameFile.GameVersion?.ToString();
            item.IndexerFlags = (int)gameFile.IndexerFlags;
            item.Size = gameFile.Size;
            item.Rejections = Enumerable.Empty<ImportRejection>();
            item.GameFileId = gameFile.Id;
            item.CustomFormats = _formatCalculator.ParseCustomFormat(gameFile, game);

            return item;
        }

        public void Execute(ManualImportCommand message)
        {
            _logger.ProgressTrace("Manually importing {0} files using mode {1}", message.Files.Count, message.ImportMode);

            var imported = new List<ImportResult>();
            var importedTrackedDownload = new List<ManuallyImportedFile>();

            // Loose files picked for one game are the parts of one release (a
            // .exe and its .bin files), not alternatives for each other: the
            // first replaces the existing base like any base import, and the
            // rest join it under their own names.
            var looseFileCounts = message.Files
                .Where(f => _diskProvider.FileExists(f.Path))
                .Select(f => (f.GameId, f.Path))
                .Distinct()
                .GroupBy(f => f.GameId)
                .ToDictionary(g => g.Key, g => g.Count());
            var gamesWithImportedLead = new HashSet<int>();

            for (var i = 0; i < message.Files.Count; i++)
            {
                _logger.ProgressTrace("Processing file {0} of {1}", i + 1, message.Files.Count);

                var file = message.Files[i];
                var game = _gameService.GetGame(file.GameId);

                // The item can vanish between listing and import (an earlier item
                // moved it, or the download client cleaned up). Skip just this
                // one instead of letting the exception abort the whole batch.
                if (!_diskProvider.FolderExists(file.Path) && !_diskProvider.FileExists(file.Path))
                {
                    var missingMessage = $"File no longer exists: {file.Path}";

                    _logger.Warn(missingMessage);

                    imported.Add(new ImportResult(
                        new ImportDecision(
                            new LocalGame { Path = file.Path, Game = game },
                            new ImportRejection(ImportRejectionReason.InvalidFilePath, missingMessage)),
                        missingMessage));

                    continue;
                }

                var fileGameInfo = Parser.Parser.ParseGamePath(file.Path) ?? new ParsedGameInfo();

                // user-chosen ?? item's own name (via ParseManualVersion) ??
                // scan of files inside the folder. Computed once; GetFolderVersion
                // walks the whole folder.
                var finalVersion = ParseManualVersion(file.Version, file.Path) ?? GetFolderVersion(file.Path);
                fileGameInfo.GameVersion = finalVersion ?? fileGameInfo.GameVersion;
                var existingFile = game.Path.IsParentPath(file.Path);
                TrackedDownload trackedDownload = null;

                var localGame = new LocalGame
                {
                    ExistingFile = existingFile,
                    FileGameInfo = fileGameInfo,
                    Path = file.Path,
                    ReleaseGroup = file.ReleaseGroup,
                    Quality = file.Quality,
                    Languages = file.Languages,
                    IndexerFlags = (IndexerFlags)file.IndexerFlags,
                    Game = game,
                    Size = 0
                };

                if (file.DownloadId.IsNotNullOrWhiteSpace())
                {
                    trackedDownload = _trackedDownloadService.Find(file.DownloadId);
                    localGame.DownloadClientGameInfo = trackedDownload?.RemoteGame?.ParsedGameInfo;
                    localGame.DownloadItem = trackedDownload?.DownloadItem;
                }

                if (file.FolderName.IsNotNullOrWhiteSpace())
                {
                    localGame.FolderGameInfo = Parser.Parser.ParseGameTitle(file.FolderName);
                    localGame.SceneSource = !existingFile;
                }

                // Phase one of archive-on-import. This path builds its own decision
                // and never goes through GetImportDecisions, so without the peek a
                // PC release in a .zip was imported as the archive file itself and
                // never unpacked (gamarr-app/Gamarr#278). Must precede Augment,
                // which reads the size and path.
                _importDecisionMaker.InspectArchive(localGame);

                // Augment game file so imported files have all additional information an automatic import would
                localGame = _aggregationService.Augment(localGame, trackedDownload?.DownloadItem);

                // Apply the user-chosen values.
                localGame.Game = game;
                localGame.ReleaseGroup = file.ReleaseGroup;
                localGame.Quality = file.Quality;
                localGame.Languages = file.Languages;
                localGame.IndexerFlags = (IndexerFlags)file.IndexerFlags;
                localGame.FileGameInfo.GameVersion = finalVersion ?? localGame.FileGameInfo.GameVersion;

                localGame.CustomFormats = _formatCalculator.ParseCustomFormat(localGame);
                localGame.CustomFormatScore = localGame.Game.QualityProfile?.CalculateCustomFormatScore(localGame.CustomFormats) ?? 0;

                // The user may override the quality, version and so on, but not
                // the safety rules: manual import skips the decision engine, so
                // the checks that protect existing files have to be run here.
                // A release for another platform would otherwise replace this
                // entry's base game (and, before #275, its Updates folder), and
                // an archive that could not be inspected would be copied across
                // verbatim.
                var guardRejection = GetGuardRejection(localGame);

                if (guardRejection != null)
                {
                    _logger.Warn("Manual import of {0} into {1} refused: {2}", file.Path, game, guardRejection.Message);

                    imported.Add(new ImportResult(
                        new ImportDecision(localGame, guardRejection),
                        guardRejection.Message));

                    continue;
                }

                localGame.SetRole = GetSetRole(localGame, file, existingFile, looseFileCounts, gamesWithImportedLead);

                // TODO: Cleanup non-tracked downloads
                var importDecision = new ImportDecision(localGame);
                var importedNow = new List<ImportResult>();

                if (trackedDownload == null)
                {
                    importedNow.AddRange(_importApprovedGame.Import(new List<ImportDecision> { importDecision }, !existingFile, null, message.ImportMode));
                    imported.AddRange(importedNow);
                }
                else
                {
                    var importResult = _importApprovedGame.Import(new List<ImportDecision> { importDecision }, true, trackedDownload.DownloadItem, message.ImportMode).First();

                    importedNow.Add(importResult);
                    imported.Add(importResult);

                    importedTrackedDownload.Add(new ManuallyImportedFile
                    {
                        TrackedDownload = trackedDownload,
                        ImportResult = importResult
                    });
                }

                // The set only has a lead once one actually landed; if it failed,
                // the next file takes the lead instead of joining nothing.
                if (localGame.SetRole == ImportSetRole.Lead && importedNow.Any(r => r.Result == ImportResultType.Imported))
                {
                    gamesWithImportedLead.Add(game.Id);
                }
            }

            _logger.ProgressTrace("Manually imported {0} files", imported.Count);

            // A run where nothing was imported must not finish as a success:
            // the UI closes the modal on completion and the user sees nothing
            // happen (gamarr-app/Gamarr#276). Partial success stays a success.
            if (imported.Count > 0 && imported.All(i => i.Result != ImportResultType.Imported))
            {
                var reasons = imported
                    .SelectMany(i => i.Errors)
                    .Distinct()
                    .ToList();

                var failureMessage = string.Format(
                    "Manual import failed for {0} file(s): {1}",
                    imported.Count,
                    reasons.Any() ? string.Join("; ", reasons) : "see the log for details");

                // Hand Sentry the first cause that points at a Gamarr bug so it
                // gets a real stack. When every cause is the user's environment
                // or a deliberate refusal, there is nothing for us to fix.
                var bug = imported
                    .Select(i => i.Exception)
                    .FirstOrDefault(e => e != null && !IsEnvironmentalImportFailure(e));

                if (bug != null)
                {
                    throw new CommandFailedException(failureMessage, bug);
                }

                throw new ManualImportRefusedException(failureMessage);
            }

            foreach (var groupedTrackedDownload in importedTrackedDownload.GroupBy(i => i.TrackedDownload.DownloadItem.DownloadId).ToList())
            {
                var trackedDownload = groupedTrackedDownload.First().TrackedDownload;

                var importGame = groupedTrackedDownload.First().ImportResult.ImportDecision.LocalGame.Game;
                var outputPath = (trackedDownload.ImportItem ?? trackedDownload.DownloadItem).OutputPath.FullPath;

                if (_diskProvider.FolderExists(outputPath))
                {
                    if (_downloadedGameImportService.ShouldDeleteFolder(
                            new DirectoryInfo(outputPath),
                            importGame) && trackedDownload.DownloadItem.CanMoveFiles)
                    {
                        _diskProvider.DeleteFolder(outputPath, true);
                    }
                }

                if (groupedTrackedDownload.Select(c => c.ImportResult).Any(c => c.Result == ImportResultType.Imported))
                {
                    trackedDownload.State = TrackedDownloadState.Imported;
                    _eventAggregator.PublishEvent(new DownloadCompletedEvent(trackedDownload, importGame.Id));
                }
            }
        }

        // Which part a loose file plays when several are imported for one game in
        // one run. Only a plain base import takes part: folders import whole,
        // files already inside the game folder are not moved, components land in
        // their own subfolder and an archive entry is named from the archive.
        private ImportSetRole GetSetRole(LocalGame localGame, ManualImportFile file, bool existingFile, Dictionary<int, int> looseFileCounts, HashSet<int> gamesWithImportedLead)
        {
            if (existingFile || localGame.IsComponentRelease || localGame.ArchiveInspection != null)
            {
                return ImportSetRole.None;
            }

            if (!looseFileCounts.TryGetValue(file.GameId, out var count) || count < 2)
            {
                return ImportSetRole.None;
            }

            return gamesWithImportedLead.Contains(file.GameId) ? ImportSetRole.Member : ImportSetRole.Lead;
        }

        private static string GetVersionString(LocalGame localGame)
        {
            var version = localGame.GameVersion;

            if (version?.HasValue == true)
            {
                return version.ToString();
            }

            var filenameVersion = QualityParser.ParseGameVersion(Path.GetFileName(localGame.Path));

            return filenameVersion.HasValue ? filenameVersion.ToString() : null;
        }

        private static GameVersion ParseManualVersion(string version, string path)
        {
            if (GameVersion.TryParse(version, out var parsedVersion))
            {
                return parsedVersion;
            }

            var filenameVersion = QualityParser.ParseGameVersion(Path.GetFileName(path));

            return filenameVersion.HasValue ? filenameVersion : null;
        }

        private GameVersion GetFolderVersion(string path)
        {
            if (!_diskProvider.FolderExists(path))
            {
                return null;
            }

            // Ordered so the result doesn't depend on filesystem enumeration
            // order when several files inside carry version tokens.
            return _diskProvider.GetFiles(path, true)
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                .Select(file => QualityParser.ParseGameVersion(Path.GetFileName(file)))
                .FirstOrDefault(version => version.HasValue);
        }
    }
}
