using System;
using System.IO;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.MediaFiles
{
    public interface IMoveGameFiles
    {
        GameFile MoveGameFile(GameFile gameFile, Game game);
        GameFile MoveGameFile(GameFile gameFile, LocalGame localGame);
        GameFile CopyGameFile(GameFile gameFile, LocalGame localGame);
    }

    public class GameFileMovingService : IMoveGameFiles
    {
        private readonly IUpdateGameFileService _updateGameFileService;
        private readonly IBuildFileNames _buildFileNames;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IDiskProvider _diskProvider;
        private readonly IMediaFileAttributeService _mediaFileAttributeService;
        private readonly IImportScript _scriptImportDecider;
        private readonly IGameArchiveExtractor _gameArchiveExtractor;
        private readonly IImportGameFolders _gameFolderImporter;
        private readonly IRootFolderService _rootFolderService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public GameFileMovingService(IUpdateGameFileService updateGameFileService,
                                IBuildFileNames buildFileNames,
                                IDiskTransferService diskTransferService,
                                IDiskProvider diskProvider,
                                IMediaFileAttributeService mediaFileAttributeService,
                                IImportScript scriptImportDecider,
                                IGameArchiveExtractor gameArchiveExtractor,
                                IImportGameFolders gameFolderImporter,
                                IRootFolderService rootFolderService,
                                IMediaFileService mediaFileService,
                                IEventAggregator eventAggregator,
                                IConfigService configService,
                                Logger logger)
        {
            _updateGameFileService = updateGameFileService;
            _buildFileNames = buildFileNames;
            _diskTransferService = diskTransferService;
            _diskProvider = diskProvider;
            _mediaFileAttributeService = mediaFileAttributeService;
            _scriptImportDecider = scriptImportDecider;
            _gameArchiveExtractor = gameArchiveExtractor;
            _gameFolderImporter = gameFolderImporter;
            _rootFolderService = rootFolderService;
            _mediaFileService = mediaFileService;
            _eventAggregator = eventAggregator;
            _configService = configService;
            _logger = logger;
        }

        public GameFile MoveGameFile(GameFile gameFile, Game game)
        {
            var newFileName = _buildFileNames.BuildFileName(game, gameFile);
            var filePath = _buildFileNames.BuildFilePath(game, newFileName, Path.GetExtension(gameFile.RelativePath));

            EnsureGameFolder(gameFile, game, filePath);

            _logger.Debug("Renaming game file: {0} to {1}", gameFile, filePath);

            return TransferFile(gameFile, game, filePath, TransferMode.Move);
        }

        public GameFile MoveGameFile(GameFile gameFile, LocalGame localGame)
        {
            var sourcePath = localGame.Path;
            var isFolder = _diskProvider.FolderExists(sourcePath);

            // A whole-archive extract lands as a folder even though its source
            // path is a file, so it needs the folder destination too.
            var isFolderDestination = isFolder || IsWholeArchiveExtraction(localGame);

            var destinationPath = ResolveImportDestination(gameFile, localGame, isFolderDestination);

            _logger.Debug("Moving game {0}: {1} to {2}", isFolderDestination ? "folder" : "file", sourcePath, destinationPath);

            return TransferGamePath(gameFile, localGame.Game, sourcePath, destinationPath, TransferMode.Move, isFolder, localGame);
        }

        public GameFile CopyGameFile(GameFile gameFile, LocalGame localGame)
        {
            var sourcePath = localGame.Path;
            var isFolder = _diskProvider.FolderExists(sourcePath);

            // Same file-source-but-folder-destination case as the move path.
            var isFolderDestination = isFolder || IsWholeArchiveExtraction(localGame);

            var destinationPath = ResolveImportDestination(gameFile, localGame, isFolderDestination);

            if (_configService.CopyUsingHardlinks && !isFolder && localGame.ArchiveInspection == null)
            {
                _logger.Debug("Attempting to hardlink game file: {0} to {1}", sourcePath, destinationPath);
                return TransferGamePath(gameFile, localGame.Game, sourcePath, destinationPath, TransferMode.HardLinkOrCopy, isFolder, localGame);
            }

            if (_configService.CopyUsingHardlinks && localGame.ArchiveInspection != null)
            {
                // Say so explicitly: to a seedbox user who hardlinks everything,
                // a silent copy here reads as a hardlinking regression. True for
                // both modes — compressed bytes can never be hardlinked into
                // place, whether one entry or the whole tree comes out.
                _logger.Debug("Not hardlinking {0}: the game {1} has to be extracted from the archive",
                    sourcePath,
                    IsWholeArchiveExtraction(localGame) ? "folder" : "file");
            }

            _logger.Debug("Copying game {0}: {1} to {2}", isFolderDestination ? "folder" : "file", sourcePath, destinationPath);
            return TransferGamePath(gameFile, localGame.Game, sourcePath, destinationPath, TransferMode.Copy, isFolder, localGame);
        }

        // Where an import lands. The game folder is guarded against being recreated
        // on the local OS disk when the root folder (NAS/external mount) is
        // missing, and GameFolderCreatedEvent is published for new folders.
        private string ResolveImportDestination(GameFile gameFile, LocalGame localGame, bool isFolderDestination)
        {
            var destinationPath = GameImportDestination.Resolve(_buildFileNames, gameFile, localGame, isFolderDestination);

            EnsureGameFolder(gameFile, localGame, destinationPath);

            return destinationPath;
        }

        private GameFile TransferGamePath(GameFile gameFile, Game game, string sourcePath, string destinationPath, TransferMode mode, bool isFolder, LocalGame localGame = null)
        {
            Ensure.That(gameFile, () => gameFile).IsNotNull();
            Ensure.That(game, () => game).IsNotNull();
            Ensure.That(destinationPath, () => destinationPath).IsValidPath(PathValidationType.CurrentOs);

            // Whole-archive mode: the source is a file but the import unit is the
            // tree inside it, so neither TransferFolder nor TransferFile applies.
            if (IsWholeArchiveExtraction(localGame))
            {
                return _gameFolderImporter.ExtractArchive(gameFile, game, destinationPath, localGame, CreateFolder);
            }

            if (isFolder)
            {
                return _gameFolderImporter.TransferFolder(gameFile, game, sourcePath, destinationPath, mode, localGame, CreateFolder);
            }

            // Original file-based logic
            return TransferFile(gameFile, game, destinationPath, mode, localGame);
        }

        private GameFile TransferFile(GameFile gameFile, Game game, string destinationFilePath, TransferMode mode, LocalGame localGame = null)
        {
            Ensure.That(gameFile, () => gameFile).IsNotNull();
            Ensure.That(game, () => game).IsNotNull();
            Ensure.That(destinationFilePath, () => destinationFilePath).IsValidPath(PathValidationType.CurrentOs);

            var gameFilePath = gameFile.Path ?? Path.Combine(game.Path, gameFile.RelativePath);

            if (!_diskProvider.FileExists(gameFilePath))
            {
                throw new FileNotFoundException("Game file path does not exist", gameFilePath);
            }

            if (gameFilePath == destinationFilePath)
            {
                throw new SameFilenameException("File not moved, source and destination are the same", gameFilePath);
            }

            var destinationRelativePath = game.Path.GetRelativePath(destinationFilePath);

            EnsureDestinationFree(gameFile, game, gameFilePath, destinationFilePath, destinationRelativePath);

            gameFile.RelativePath = destinationRelativePath;

            if (localGame is not null)
            {
                localGame.FileNameBeforeRename = gameFile.RelativePath;
            }

            if (localGame?.ArchiveInspection != null)
            {
                // Phase two of archive-wrapped import. The custom script path is
                // bypassed on purpose: a script handed the archive path cannot do
                // the right thing with it, and the extracted file is what the
                // library expects to find at the destination.
                _gameArchiveExtractor.ExtractEntry(localGame.ArchiveInspection, destinationFilePath);
            }
            else if (localGame is not null && _scriptImportDecider.TryImport(gameFilePath, destinationFilePath, localGame, gameFile, mode) is var scriptImportDecision && scriptImportDecision != ScriptImportDecision.DeferMove)
            {
                if (scriptImportDecision == ScriptImportDecision.RenameRequested)
                {
                    try
                    {
                        MoveGameFile(gameFile, game);
                    }
                    catch (SameFilenameException)
                    {
                        _logger.Debug("No rename was required. File already exists at destination.");
                    }
                }
            }
            else
            {
                _diskTransferService.TransferFile(gameFilePath, destinationFilePath, mode);
            }

            _updateGameFileService.ChangeFileDateForFile(gameFile, game);

            try
            {
                _mediaFileAttributeService.SetFolderLastWriteTime(game.Path, gameFile.DateAdded);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to set last write time");
            }

            _mediaFileAttributeService.SetFilePermissions(destinationFilePath);

            return gameFile;
        }

        // The single guard against two files of one game sharing a destination,
        // for every way a file gets there: import (move, copy, script, archive
        // entry) and rename. The disk transfer refuses an existing target on its
        // own, but an archive entry is extracted over whatever is there, and a
        // tracked file whose bytes are gone from disk would otherwise be given a
        // different file's name.
        private void EnsureDestinationFree(GameFile gameFile, Game game, string sourcePath, string destinationFilePath, string destinationRelativePath)
        {
            // A rename that only changes case reaches the same file on a
            // case-insensitive disk; it is the file itself, not a second one.
            var isSameFile = sourcePath.PathEquals(destinationFilePath, StringComparison.InvariantCultureIgnoreCase);

            if (!isSameFile && _diskProvider.FileExists(destinationFilePath))
            {
                throw new DestinationAlreadyExistsException($"Destination {destinationFilePath} already exists.");
            }

            if (GameFileDestinations.IsHeldByAnotherFile(_mediaFileService.GetFilesByGame(game.Id), gameFile, destinationRelativePath))
            {
                throw new DestinationAlreadyExistsException($"Destination {destinationFilePath} already belongs to another file of {game.Title}.");
            }
        }

        private static bool IsWholeArchiveExtraction(LocalGame localGame)
        {
            return localGame?.ArchiveInspection?.ExtractWholeArchive == true;
        }

        private void EnsureGameFolder(GameFile gameFile, LocalGame localGame, string filePath)
        {
            EnsureGameFolder(gameFile, localGame.Game, filePath);
        }

        private void EnsureGameFolder(GameFile gameFile, Game game, string filePath)
        {
            var gameFileFolder = Path.GetDirectoryName(filePath);
            var gameFolder = game.Path;

            // Folder-based game files pass the game folder itself as filePath;
            // its "directory" would be the root folder, which must never be
            // (re)created here — only the game folder is.
            if (filePath.PathEquals(gameFolder))
            {
                gameFileFolder = gameFolder;
            }

            var rootFolder = _rootFolderService.GetBestRootFolderPath(gameFolder);

            if (rootFolder.IsNullOrWhiteSpace())
            {
                throw new RootFolderNotFoundException($"Root folder was not found, '{gameFolder}' is not a subdirectory of a defined root folder.");
            }

            if (!_diskProvider.FolderExists(rootFolder))
            {
                throw new RootFolderNotFoundException($"Root folder '{rootFolder}' was not found.");
            }

            var changed = false;
            var newEvent = new GameFolderCreatedEvent(game, gameFile);

            if (!_diskProvider.FolderExists(gameFolder))
            {
                CreateFolder(gameFolder);
                newEvent.GameFolder = gameFolder;
                changed = true;
            }

            if (gameFolder != gameFileFolder && !_diskProvider.FolderExists(gameFileFolder))
            {
                CreateFolder(gameFileFolder);
                newEvent.GameFileFolder = gameFileFolder;
                changed = true;
            }

            if (changed)
            {
                _eventAggregator.PublishEvent(newEvent);
            }
        }

        private void CreateFolder(string directoryName)
        {
            Ensure.That(directoryName, () => directoryName).IsNotNullOrWhiteSpace();

            var parentFolder = new OsPath(directoryName).Directory.FullPath;
            if (!_diskProvider.FolderExists(parentFolder))
            {
                CreateFolder(parentFolder);
            }

            try
            {
                _diskProvider.CreateFolder(directoryName);
            }
            catch (IOException ex)
            {
                _logger.Error(ex, "Unable to create directory: {0}", directoryName);
            }

            _mediaFileAttributeService.SetFolderPermissions(directoryName);
        }
    }
}
