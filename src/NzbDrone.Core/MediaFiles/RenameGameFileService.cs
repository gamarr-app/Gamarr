using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.Organizer;

namespace NzbDrone.Core.MediaFiles
{
    public interface IRenameGameFileService
    {
        List<RenameGameFilePreview> GetRenamePreviews(List<int> gameIds);
    }

    public class RenameGameFileService : IRenameGameFileService,
                                          IExecute<RenameFilesCommand>,
                                          IExecute<RenameGameCommand>
    {
        private readonly IGameService _gameService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMoveGameFiles _gameFileMover;
        private readonly IEventAggregator _eventAggregator;
        private readonly IBuildFileNames _filenameBuilder;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public RenameGameFileService(IGameService gameService,
                                      IMediaFileService mediaFileService,
                                      IMoveGameFiles gameFileMover,
                                      IEventAggregator eventAggregator,
                                      IBuildFileNames filenameBuilder,
                                      IDiskProvider diskProvider,
                                      Logger logger)
        {
            _gameService = gameService;
            _mediaFileService = mediaFileService;
            _gameFileMover = gameFileMover;
            _eventAggregator = eventAggregator;
            _filenameBuilder = filenameBuilder;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public List<RenameGameFilePreview> GetRenamePreviews(List<int> gameIds)
        {
            // A preview can be requested for a game deleted in another tab;
            // preview what still exists rather than 500.
            var games = _gameService.FindGames(gameIds);
            var gameFiles = _mediaFileService.GetFilesByGames(gameIds).ToLookup(f => f.GameId);

            return games.SelectMany(game =>
                {
                    var files = gameFiles[game.Id].ToList();

                    return GetPreviews(game, files);
                })
                .ToList();
        }

        private IEnumerable<RenameGameFilePreview> GetPreviews(Game game, List<GameFile> files)
        {
            // Names as they will stand once the offered renames are applied in
            // order: every file keeps its own name until it is given a new one.
            var heldNames = files.ToList();

            foreach (var file in files)
            {
                // Skip folder-based GameFiles (they represent the game folder itself)
                if (file.IsFolder(game))
                {
                    continue;
                }

                if (!file.HasRenameableExtension())
                {
                    continue;
                }

                var gameFilePath = file.GetPath(game);

                // Component subfolder units (Updates/<version>, DLC/<name>)
                // are directories too; an extension-less folder name crashed
                // BuildFilePath's extension check (Sentry 7649288954).
                if (_diskProvider.FolderExists(gameFilePath))
                {
                    continue;
                }

                // Missing on disk (deleted outside the app): nothing to rename,
                // so don't offer it. A rescan removes the stale row.
                if (!_diskProvider.FileExists(gameFilePath))
                {
                    continue;
                }

                var newName = _filenameBuilder.BuildFileName(game, file);
                var newPath = _filenameBuilder.BuildFilePath(game, newName, System.IO.Path.GetExtension(gameFilePath));

                if (!gameFilePath.PathEquals(newPath, StringComparison.Ordinal))
                {
                    var newRelativePath = game.Path.GetRelativePath(newPath);

                    // Several files can render to one name (the format has no
                    // token that tells parts of a release apart). Offering that
                    // rename would only fail when it runs, so leave the file as
                    // it is.
                    if (GameFileDestinations.IsHeldByAnotherFile(heldNames, file, newRelativePath))
                    {
                        _logger.Debug("Not offering to rename {0} to {1}: another file of {2} already has that name", file.RelativePath, newRelativePath, game.Title);
                        continue;
                    }

                    heldNames.Remove(file);
                    heldNames.Add(new GameFile { Id = file.Id, RelativePath = newRelativePath });

                    yield return new RenameGameFilePreview
                    {
                        GameId = game.Id,
                        GameFileId = file.Id,
                        ExistingPath = file.RelativePath,

                        NewPath = newRelativePath
                    };
                }
            }
        }

        private List<RenamedGameFile> RenameFiles(List<GameFile> gameFiles, Game game)
        {
            var renamed = new List<RenamedGameFile>();

            foreach (var gameFile in gameFiles)
            {
                // Skip folder-based GameFiles (they represent the game folder itself)
                if (gameFile.IsFolder(game))
                {
                    continue;
                }

                if (!gameFile.HasRenameableExtension())
                {
                    continue;
                }

                var previousRelativePath = gameFile.RelativePath;
                var previousPath = gameFile.GetPath(game);

                // Component subfolder units are directories — not renameable
                // as files (see GetPreviews).
                if (_diskProvider.FolderExists(previousPath))
                {
                    continue;
                }

                if (!_diskProvider.FileExists(previousPath))
                {
                    _logger.Warn("Game file is missing on disk, skipping rename (a rescan will remove it): {0}", previousPath);
                    continue;
                }

                try
                {
                    _logger.Debug("Renaming game file: {0}", gameFile);
                    _gameFileMover.MoveGameFile(gameFile, game);

                    _mediaFileService.Update(gameFile);
                    _gameService.UpdateGame(game);
                    renamed.Add(new RenamedGameFile
                                {
                                    GameFile = gameFile,
                                    PreviousRelativePath = previousRelativePath,
                                    PreviousPath = previousPath
                                });

                    _logger.Debug("Renamed game file: {0}", gameFile);

                    _eventAggregator.PublishEvent(new GameFileRenamedEvent(game, gameFile, previousPath));
                }
                catch (FileAlreadyExistsException ex)
                {
                    _logger.Warn("File not renamed, there is already a file at the destination: {0}", ex.Filename);
                }
                catch (DestinationAlreadyExistsException ex)
                {
                    // Another file of this game already has the name this one
                    // would get. Keep the file under the name it has.
                    _logger.Warn("File not renamed, the destination is already taken by another file: {0}", ex.Message);
                }
                catch (SameFilenameException ex)
                {
                    _logger.Debug("File not renamed, source and destination are the same: {0}", ex.Filename);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Failed to rename file: {0}", previousPath);
                }
            }

            if (renamed.Any())
            {
                _diskProvider.RemoveEmptySubfolders(game.Path);

                _eventAggregator.PublishEvent(new GameRenamedEvent(game, renamed));
            }

            return renamed;
        }

        public void Execute(RenameFilesCommand message)
        {
            var game = _gameService.FindGame(message.GameId);

            if (game == null)
            {
                _logger.Debug("Game with ID {0} no longer exists, skipping rename", message.GameId);
                _eventAggregator.PublishEvent(new RenameCompletedEvent());

                return;
            }

            // The command is queued, so files picked in the UI can be deleted or
            // replaced by a rescan before it runs. Rename the ones that still
            // belong to this game rather than failing the whole command.
            var requestedIds = message.Files.ToHashSet();
            var gameFiles = _mediaFileService.GetFilesByGame(game.Id)
                .Where(f => requestedIds.Contains(f.Id))
                .ToList();

            if (gameFiles.Count < requestedIds.Count)
            {
                _logger.Debug("{0} of {1} selected files for {2} no longer exist, skipping them", requestedIds.Count - gameFiles.Count, requestedIds.Count, game.Title);
            }

            _logger.ProgressInfo("Renaming {0} files for {1}", gameFiles.Count, game.Title);
            var renamedFiles = RenameFiles(gameFiles, game);
            _logger.ProgressInfo("{0} selected game files renamed for {1}", renamedFiles.Count, game.Title);

            _eventAggregator.PublishEvent(new RenameCompletedEvent());
        }

        public void Execute(RenameGameCommand message)
        {
            _logger.Debug("Renaming game files for selected game");

            // Queued command: any of these games can be deleted before it runs.
            var gamesToRename = _gameService.FindGames(message.GameIds);

            if (gamesToRename.Count != message.GameIds.Distinct().Count())
            {
                _logger.Debug("Some selected games no longer exist, renaming the remaining {0}", gamesToRename.Count);
            }

            foreach (var game in gamesToRename)
            {
                var gameFiles = _mediaFileService.GetFilesByGame(game.Id);
                _logger.ProgressInfo("Renaming game files for {0}", game.Title);
                var renamedFiles = RenameFiles(gameFiles, game);
                _logger.ProgressInfo("{0} game files renamed for {1}", renamedFiles.Count, game.Title);
            }

            _eventAggregator.PublishEvent(new RenameCompletedEvent());
        }
    }
}
