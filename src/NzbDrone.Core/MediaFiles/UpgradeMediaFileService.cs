using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles
{
    public interface IUpgradeMediaFiles
    {
        GameFileMoveResult UpgradeGameFile(GameFile gameFile, LocalGame localGame, bool copyOnly = false);
    }

    public class UpgradeMediaFileService : IUpgradeMediaFiles
    {
        private readonly IRecycleBinProvider _recycleBinProvider;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMoveGameFiles _gameFileMover;
        private readonly IDiskProvider _diskProvider;
        private readonly IGameArchiveService _gameArchiveService;
        private readonly Logger _logger;

        public UpgradeMediaFileService(IRecycleBinProvider recycleBinProvider,
                                       IMediaFileService mediaFileService,
                                       IMoveGameFiles gameFileMover,
                                       IDiskProvider diskProvider,
                                       IGameArchiveService gameArchiveService,
                                       Logger logger)
        {
            _recycleBinProvider = recycleBinProvider;
            _mediaFileService = mediaFileService;
            _gameFileMover = gameFileMover;
            _diskProvider = diskProvider;
            _gameArchiveService = gameArchiveService;
            _logger = logger;
        }

        public GameFileMoveResult UpgradeGameFile(GameFile gameFile, LocalGame localGame, bool copyOnly = false)
        {
            _logger.Trace("Upgrading game file.");

            ArchiveImportRules.EnsurePlayable(_gameArchiveService, localGame, _logger);

            var moveFileResult = new GameFileMoveResult();

            var existingFile = localGame.Game.GameFileId > 0 ? localGame.Game.GameFile : null;

            var rootFolder = _diskProvider.GetParentFolder(localGame.Game.Path);

            // If there are existing game files and the root folder is missing, throw, so the old file isn't left behind during the import process.
            if (existingFile != null && !_diskProvider.FolderExists(rootFolder))
            {
                throw new RootFolderNotFoundException($"Root folder '{rootFolder}' was not found.");
            }

            if (AlongsideImport.TryImport(_gameFileMover, gameFile, localGame, copyOnly, moveFileResult, _logger))
            {
                return moveFileResult;
            }

            // The primary pointer is not a base test: it can sit on a DLC or update
            // unit. A base import must never recycle one of those as "the old
            // base", so only a base-unit record is ever replaced here.
            if (existingFile != null && !GameFileUnit.IsBase(existingFile))
            {
                _logger.Warn("Primary file {0} of {1} is a DLC/update unit, not the base game; leaving it in place", existingFile.RelativePath, localGame.Game);
                existingFile = null;
            }

            if (existingFile != null)
            {
                BaseGameReplacement.EnsureImportSurvives(_diskProvider, localGame, existingFile);

                string recycleBinPath = null;

                // Handle folder-based GameFiles (RelativePath is empty)
                if (existingFile.IsFolder(localGame.Game))
                {
                    BaseGameReplacement.RecycleBaseFolder(_diskProvider, _recycleBinProvider, localGame.Game.Path, _logger);
                }
                else
                {
                    var gameFilePath = existingFile.GetPath(localGame.Game);

                    _logger.Debug("Removing existing game file: {0}", existingFile);

                    // The existing record can be a folder unit inside the game folder
                    // (Updates/<version>, DLC/<name>) as well as a file.
                    var recycled = GameFileRecycler.Recycle(_diskProvider, _recycleBinProvider, rootFolder, gameFilePath, out recycleBinPath);

                    if (recycled == RecycledPathKind.Missing)
                    {
                        _logger.Warn("Existing game file missing from disk: {0}", gameFilePath);
                    }
                }

                moveFileResult.OldFiles.Add(new DeletedGameFile(existingFile, recycleBinPath));
                _mediaFileService.Delete(existingFile, DeleteMediaFileReason.Upgrade);
            }

            localGame.OldFiles = moveFileResult.OldFiles;

            if (copyOnly)
            {
                moveFileResult.GameFile = _gameFileMover.CopyGameFile(gameFile, localGame);
            }
            else
            {
                moveFileResult.GameFile = _gameFileMover.MoveGameFile(gameFile, localGame);
            }

            return moveFileResult;
        }
    }
}
