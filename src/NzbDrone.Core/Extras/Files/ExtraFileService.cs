using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Events;

namespace NzbDrone.Core.Extras.Files
{
    public interface IExtraFileService<TExtraFile>
        where TExtraFile : ExtraFile, new()
    {
        List<TExtraFile> GetFilesByGame(int gameId);
        List<TExtraFile> GetFilesByGameFile(int gameFileId);
        TExtraFile FindByPath(int gameId, string path);
        void Upsert(TExtraFile extraFile);
        void Upsert(List<TExtraFile> extraFiles);
        void Delete(int id);
        void DeleteMany(IEnumerable<int> ids);
    }

    public abstract class ExtraFileService<TExtraFile> : IExtraFileService<TExtraFile>,
                                                         IHandleAsync<GameFileDeletedEvent>,
                                                         IHandleAsync<GamesDeletedEvent>
        where TExtraFile : ExtraFile, new()
    {
        private readonly IExtraFileRepository<TExtraFile> _repository;
        private readonly IGameService _gameService;
        private readonly IDiskProvider _diskProvider;
        private readonly IRecycleBinProvider _recycleBinProvider;
        private readonly Logger _logger;

        public ExtraFileService(IExtraFileRepository<TExtraFile> repository,
                                IGameService gameService,
                                IDiskProvider diskProvider,
                                IRecycleBinProvider recycleBinProvider,
                                Logger logger)
        {
            _repository = repository;
            _gameService = gameService;
            _diskProvider = diskProvider;
            _recycleBinProvider = recycleBinProvider;
            _logger = logger;
        }

        public List<TExtraFile> GetFilesByGame(int gameId)
        {
            return _repository.GetFilesByGame(gameId);
        }

        public List<TExtraFile> GetFilesByGameFile(int gameFileId)
        {
            return _repository.GetFilesByGameFile(gameFileId);
        }

        public TExtraFile FindByPath(int gameId, string path)
        {
            return _repository.FindByPath(gameId, path);
        }

        public void Upsert(TExtraFile extraFile)
        {
            Upsert(new List<TExtraFile> { extraFile });
        }

        public void Upsert(List<TExtraFile> extraFiles)
        {
            extraFiles.ForEach(m =>
            {
                m.LastUpdated = DateTime.UtcNow;

                if (m.Id == 0)
                {
                    m.Added = m.LastUpdated;
                }
            });

            _repository.InsertMany(extraFiles.Where(m => m.Id == 0).ToList());
            _repository.UpdateMany(extraFiles.Where(m => m.Id > 0).ToList());
        }

        public void Delete(int id)
        {
            _repository.Delete(id);
        }

        public void DeleteMany(IEnumerable<int> ids)
        {
            _repository.DeleteMany(ids);
        }

        public void HandleAsync(GamesDeletedEvent message)
        {
            _repository.DeleteForGames(message.Games.Select(m => m.Id).ToList());
        }

        public void HandleAsync(GameFileDeletedEvent message)
        {
            var gameFile = message.GameFile;

            if (message.Reason == DeleteMediaFileReason.NoLinkedEpisodes)
            {
                _logger.Debug("Removing game file from DB as part of cleanup routine, not deleting extra files from disk.");
            }
            else
            {
                // Find, not Get: the game row is already gone when this event comes
                // from deleting the game itself, and throwing on the event
                // aggregator thread would also skip the DB cleanup below.
                var game = _gameService.FindGame(message.GameFile.GameId);

                if (game == null)
                {
                    _logger.Debug("Game with ID {0} no longer exists, not deleting extra files from disk.", message.GameFile.GameId);
                }
                else
                {
                    DeleteExtraFilesFromDisk(game, gameFile);
                }
            }

            _logger.Debug("Deleting Extra from database for game file: {0}", gameFile);
            _repository.DeleteForGameFile(gameFile.Id);
        }

        private void DeleteExtraFilesFromDisk(Game game, GameFile gameFile)
        {
            foreach (var extra in _repository.GetFilesByGameFile(gameFile.Id))
            {
                var path = Path.Combine(game.Path, extra.RelativePath);

                if (_diskProvider.FileExists(path))
                {
                    // Send to the recycling bin so they can be recovered if necessary
                    var subfolder = _diskProvider.GetParentFolder(game.Path).GetRelativePathOrEmpty(_diskProvider.GetParentFolder(path));

                    try
                    {
                        _recycleBinProvider.DeleteFile(path, subfolder);
                    }
                    catch (Exception e)
                    {
                        // Don't let one extra file's failure abort the rest or skip the DB cleanup in the caller,
                        // this runs on the event aggregator thread and there is no caller to report the error to.
                        _logger.Error(e, "Unable to delete extra file: '{0}'", path);
                    }
                }
            }
        }
    }
}
