using System.IO;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games.Commands;
using NzbDrone.Core.Games.Events;
using NzbDrone.Core.Organizer;

namespace NzbDrone.Core.Games
{
    public class MoveGameService : IExecute<MoveGameCommand>, IExecute<BulkMoveGameCommand>
    {
        private readonly IGameService _gameService;
        private readonly IBuildFileNames _filenameBuilder;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public MoveGameService(IGameService gameService,
                                 IBuildFileNames filenameBuilder,
                                 IDiskProvider diskProvider,
                                 IDiskTransferService diskTransferService,
                                 IEventAggregator eventAggregator,
                                 Logger logger)
        {
            _gameService = gameService;
            _filenameBuilder = filenameBuilder;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        private void MoveSingleGame(Game game, string sourcePath, string destinationPath, int? index = null, int? total = null)
        {
            if (destinationPath.IsNotNullOrWhiteSpace())
            {
                destinationPath = destinationPath.CollapseSeparators();
            }

            if (!sourcePath.IsPathValid(PathValidationType.CurrentOs))
            {
                _logger.Warn("Folder '{0}' for '{1}' is invalid, unable to move game. Try moving files manually", sourcePath, game.Title);
                return;
            }

            if (!_diskProvider.FolderExists(sourcePath))
            {
                _logger.Debug("Folder '{0}' for '{1}' does not exist, not moving.", sourcePath, game.Title);
                return;
            }

            if (index != null && total != null)
            {
                _logger.ProgressInfo("Moving {0} from '{1}' to '{2}' ({3}/{4})", game.Title, sourcePath, destinationPath, index + 1, total);
            }
            else
            {
                _logger.ProgressInfo("Moving {0} from '{1}' to '{2}'", game.Title, sourcePath, destinationPath);
            }

            if (sourcePath.PathEquals(destinationPath))
            {
                _logger.ProgressInfo("{0} is already in the specified location '{1}'.", game, destinationPath);
                return;
            }

            // Different strings, same folder: a UNC share and the drive mapped to
            // it, a bind mount or a symlinked root. Moving it onto itself would
            // overwrite every file with itself (deleting it) and then delete the
            // source folder, so only the path changes.
            if (_diskProvider.IsSameFile(sourcePath, destinationPath))
            {
                _logger.ProgressInfo("{0} is already in the specified location '{1}' (same folder as '{2}'), updating its path only.", game, destinationPath, sourcePath);

                game.Path = destinationPath;
                _gameService.UpdateGame(game);

                _eventAggregator.PublishEvent(new GameMovedEvent(game, sourcePath, destinationPath));
                return;
            }

            try
            {
                _diskProvider.CreateFolder(new DirectoryInfo(destinationPath).Parent.FullName);
                _diskTransferService.TransferFolder(sourcePath, destinationPath, TransferMode.Move);

                _logger.ProgressInfo("{0} moved successfully to {1}", game.Title, destinationPath);

                game.Path = destinationPath;
                _gameService.UpdateGame(game);

                _eventAggregator.PublishEvent(new GameMovedEvent(game, sourcePath, destinationPath));
            }
            catch (IOException ex)
            {
                _logger.Error(ex, "Unable to move game from '{0}' to '{1}'. Try moving files manually", sourcePath, destinationPath);

                RevertPath(game.Id, sourcePath);
            }
        }

        private void RevertPath(int gameId, string path)
        {
            // Runs from the IOException handler above: if the game was deleted
            // meanwhile there is no path left to revert, and throwing here would
            // mask the move failure we are already reporting.
            var game = _gameService.FindGame(gameId);

            if (game == null)
            {
                _logger.Debug("Game with ID {0} no longer exists, not reverting its path", gameId);
                return;
            }

            game.Path = path;
            _gameService.UpdateGame(game);
        }

        public void Execute(MoveGameCommand message)
        {
            var game = _gameService.FindGame(message.GameId);

            if (game == null)
            {
                _logger.Debug("Game with ID {0} no longer exists, skipping move", message.GameId);
                return;
            }

            MoveSingleGame(game, message.SourcePath, message.DestinationPath);
        }

        public void Execute(BulkMoveGameCommand message)
        {
            var gamesToMove = message.Games;
            var destinationRootFolder = message.DestinationRootFolder;

            _logger.ProgressInfo("Moving {0} games to '{1}'", gamesToMove.Count, destinationRootFolder);

            for (var index = 0; index < gamesToMove.Count; index++)
            {
                var s = gamesToMove[index];
                var game = _gameService.FindGame(s.GameId);

                if (game == null)
                {
                    _logger.Debug("Game with ID {0} no longer exists, skipping move", s.GameId);
                    continue;
                }

                var destinationPath = Path.Combine(destinationRootFolder, _filenameBuilder.GetGameFolder(game));

                MoveSingleGame(game, s.SourcePath, destinationPath, index, gamesToMove.Count);
            }

            _logger.ProgressInfo("Finished moving {0} games to '{1}'", gamesToMove.Count, destinationRootFolder);
        }
    }
}
