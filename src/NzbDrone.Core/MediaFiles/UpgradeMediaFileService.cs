using System.Linq;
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

            // Everything below recycles the file the game has now before the new
            // one is moved in, and with the recycle bin off that is deletion. So
            // first make sure what comes in is playable. NotArchiveSpecification
            // rejects a loose archive and the folder import splits a console
            // release into extractable units, so this is the backstop that stands
            // between anything they miss (a release folder that still carries
            // its .7z files) and the only working copy.
            var unplayableReason = _gameArchiveService.FindUnplayableImportReason(localGame);

            if (unplayableReason != null)
            {
                _logger.Warn("Not importing {0} for {1}, the existing game file is left alone: {2}", localGame.Path, localGame.Game, unplayableReason);

                throw new UnplayableImportException(unplayableReason);
            }

            var moveFileResult = new GameFileMoveResult();

            var existingFile = localGame.Game.GameFileId > 0 ? localGame.Game.GameFile : null;

            var rootFolder = _diskProvider.GetParentFolder(localGame.Game.Path);

            // If there are existing game files and the root folder is missing, throw, so the old file isn't left behind during the import process.
            if (existingFile != null && !_diskProvider.FolderExists(rootFolder))
            {
                throw new RootFolderNotFoundException($"Root folder '{rootFolder}' was not found.");
            }

            // Releases that require the base game (updates, DLC, season passes)
            // import ALONGSIDE the existing game instead of replacing it
            // (gamarr-app/Gamarr#149 phase 0): the base stays, and the release
            // lands in a typed subfolder with its own record.
            var contentType = localGame.ContentType;

            // A component never takes the base's place, whether or not a base is
            // recorded: with none, it still lands in its own subfolder instead of
            // masquerading as the base game.
            if (localGame.IsComponentRelease)
            {
                localGame.ImportSubfolder = ComponentSlot.GetImportSubfolder(localGame);

                _logger.Debug("Importing {0} release alongside existing game into {1}", contentType, localGame.ImportSubfolder);

                moveFileResult.GameFile = copyOnly
                    ? _gameFileMover.CopyGameFile(gameFile, localGame)
                    : _gameFileMover.MoveGameFile(gameFile, localGame);

                localGame.OldFiles = moveFileResult.OldFiles;

                return moveFileResult;
            }

            // A further file of a multi-file release is a part of the base the lead
            // file just replaced, not a replacement for it: recycling the existing
            // base here would delete the lead (and every part before this one).
            if (localGame.SetRole == ImportSetRole.Member)
            {
                _logger.Debug("Importing {0} as a further part of the release alongside the files already imported", localGame.Path);

                localGame.OldFiles = moveFileResult.OldFiles;

                moveFileResult.GameFile = copyOnly
                    ? _gameFileMover.CopyGameFile(gameFile, localGame)
                    : _gameFileMover.MoveGameFile(gameFile, localGame);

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
                    if (_diskProvider.FolderExists(localGame.Game.Path) &&
                        _diskProvider.GetFiles(localGame.Game.Path, true).Any())
                    {
                        _logger.Debug("Removing existing game folder contents: {0}", localGame.Game.Path);
                        BaseGameReplacement.RecycleBaseContent(_diskProvider, _recycleBinProvider, localGame.Game.Path, _logger);
                    }
                    else
                    {
                        _logger.Warn("Existing game folder empty or missing: {0}", localGame.Game.Path);
                    }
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
