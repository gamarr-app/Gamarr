using System;
using System.Collections.Generic;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.Download
{
    /// <summary>
    /// Takes the files imported from a download out of the library again, when
    /// its release is marked as failed with its files.
    /// </summary>
    public interface IImportedDownloadFileDeletion
    {
        void DeleteImportedFiles(string downloadId);
    }

    public class ImportedDownloadFileDeletion : IImportedDownloadFileDeletion
    {
        private readonly IHistoryService _historyService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDeleteMediaFiles _mediaFileDeletionService;
        private readonly IGameService _gameService;
        private readonly Logger _logger;

        public ImportedDownloadFileDeletion(IHistoryService historyService,
                                            IMediaFileService mediaFileService,
                                            IDeleteMediaFiles mediaFileDeletionService,
                                            IGameService gameService,
                                            Logger logger)
        {
            _historyService = historyService;
            _mediaFileService = mediaFileService;
            _mediaFileDeletionService = mediaFileDeletionService;
            _gameService = gameService;
            _logger = logger;
        }

        // Everything imported from this download, found through the DownloadFolderImported
        // history rows that record the resulting GameFile id (HistoryService writes "FileId"
        // there). Deleting by download id rather than by game keeps a second, good file for
        // the same game -- a DLC or component slot imported from a different release -- in place.
        public void DeleteImportedFiles(string downloadId)
        {
            var importedItems = _historyService.Find(downloadId, GameHistoryEventType.DownloadFolderImported);

            foreach (var item in importedItems)
            {
                if (!int.TryParse(item.Data.GetValueOrDefault("FileId"), out var fileId) || fileId <= 0)
                {
                    continue;
                }

                try
                {
                    var gameFile = _mediaFileService.GetGame(fileId);

                    if (gameFile == null)
                    {
                        continue;
                    }

                    var game = _gameService.GetGame(item.GameId);

                    _mediaFileDeletionService.DeleteGameFile(game, gameFile);
                }
                catch (Exception e)
                {
                    // A row already deleted by hand, or a game removed from the library, must not
                    // stop the blocklist and the client clean-up that the user actually asked for.
                    _logger.Warn(e, "Couldn't delete game file {0} imported from {1}", fileId, downloadId);
                }
            }
        }
    }
}
