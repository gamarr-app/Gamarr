using System;
using System.IO;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// The imports that land as a folder: a release folder moved or copied into
    /// the game folder, or an archive unpacked into it. The game folder itself is
    /// then the game file. The mover has already root-checked and created the game
    /// folder; <c>createFolder</c> is its folder creation, permissions included,
    /// for the subfolder of an update-alongside import.
    /// </summary>
    public interface IImportGameFolders
    {
        GameFile TransferFolder(GameFile gameFile, Game game, string sourcePath, string destinationPath, TransferMode mode, LocalGame localGame, Action<string> createFolder);

        /// <summary>
        /// Phase two of a whole-archive import. The record it leaves is the exact
        /// shape a plain folder release produces. The custom import script is
        /// bypassed for the same reason as for a single entry: a script handed the
        /// archive path cannot do the right thing with it.
        /// </summary>
        GameFile ExtractArchive(GameFile gameFile, Game game, string destinationPath, LocalGame localGame, Action<string> createFolder);
    }

    public class GameFolderImporter : IImportGameFolders
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IIgnoredExtensionService _ignoredExtensionService;
        private readonly IGameArchiveExtractor _gameArchiveExtractor;
        private readonly IUpdateGameFileService _updateGameFileService;

        public GameFolderImporter(IDiskProvider diskProvider,
                                  IDiskTransferService diskTransferService,
                                  IIgnoredExtensionService ignoredExtensionService,
                                  IGameArchiveExtractor gameArchiveExtractor,
                                  IUpdateGameFileService updateGameFileService)
        {
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _ignoredExtensionService = ignoredExtensionService;
            _gameArchiveExtractor = gameArchiveExtractor;
            _updateGameFileService = updateGameFileService;
        }

        public GameFile TransferFolder(GameFile gameFile, Game game, string sourcePath, string destinationPath, TransferMode mode, LocalGame localGame, Action<string> createFolder)
        {
            if (!_diskProvider.FolderExists(sourcePath))
            {
                throw new DirectoryNotFoundException($"Game folder path does not exist: {sourcePath}");
            }

            var importSubfolder = localGame?.ImportSubfolder;

            if (importSubfolder.IsNotNullOrWhiteSpace() && !_diskProvider.FolderExists(destinationPath))
            {
                createFolder(destinationPath);
            }

            // Move or copy the folder contents using DiskTransferService
            _diskTransferService.TransferFolder(sourcePath, destinationPath, mode, _ignoredExtensionService.IsIgnored);

            // The game folder itself IS the file, so the record names that
            // folder; update-alongside imports keep their Updates/<version>
            // subfolder.
            gameFile.RelativePath = importSubfolder.IsNotNullOrWhiteSpace() ? importSubfolder : game.GetFolderRelativePath();

            if (localGame is not null)
            {
                localGame.FileNameBeforeRename = gameFile.RelativePath;
            }

            _updateGameFileService.ChangeFileDateForFile(gameFile, game);

            return gameFile;
        }

        public GameFile ExtractArchive(GameFile gameFile, Game game, string destinationPath, LocalGame localGame, Action<string> createFolder)
        {
            var importSubfolder = localGame.ImportSubfolder;

            if (importSubfolder.IsNotNullOrWhiteSpace() && !_diskProvider.FolderExists(destinationPath))
            {
                createFolder(destinationPath);
            }

            _gameArchiveExtractor.ExtractArchive(localGame.ArchiveInspection, destinationPath);

            // Recorded as a folder release is: the folder is the file.
            gameFile.RelativePath = importSubfolder.IsNotNullOrWhiteSpace() ? importSubfolder : game.GetFolderRelativePath();
            localGame.FileNameBeforeRename = gameFile.RelativePath;

            _updateGameFileService.ChangeFileDateForFile(gameFile, game);

            return gameFile;
        }
    }
}
