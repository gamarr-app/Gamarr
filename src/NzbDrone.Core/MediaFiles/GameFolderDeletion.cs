using System;
using System.Linq;
using System.Net;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// What deleting a game file record that is the game folder itself takes
    /// off the disk, once the root folder has been checked.
    /// </summary>
    internal static class GameFolderDeletion
    {
        public static void Recycle(IDiskProvider diskProvider, IRecycleBinProvider recycleBinProvider, IMediaFileService mediaFileService, Game game, GameFile gameFile, Logger logger)
        {
            ComponentDeletion.EnsureNoComponentsInside(game, gameFile, mediaFileService, logger);

            if (diskProvider.FolderExists(game.Path) &&
                diskProvider.GetFiles(game.Path, true).Any())
            {
                logger.Info("Deleting game folder contents: {0}", game.Path);

                try
                {
                    recycleBinProvider.DeleteFolder(game.Path);
                }
                catch (Exception e)
                {
                    logger.Log(DiskErrors.IsEnvironmental(e) ? LogLevel.Warn : LogLevel.Error, e, "Unable to delete game folder");
                    throw new NzbDroneClientException(HttpStatusCode.Conflict, "Unable to delete game folder: {0}", e.Message);
                }
            }
            else
            {
                logger.Warn("Game folder is empty or missing, removing the database entry only: {0}", game.Path);
            }
        }
    }
}
