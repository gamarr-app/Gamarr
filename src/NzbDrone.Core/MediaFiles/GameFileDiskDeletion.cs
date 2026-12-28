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
    /// What deleting one game file record takes off the disk, once the root
    /// folder has been checked.
    /// </summary>
    internal static class GameFileDiskDeletion
    {
        public static void Recycle(IDiskProvider diskProvider, IRecycleBinProvider recycleBinProvider, IMediaFileService mediaFileService, Game game, GameFile gameFile, Logger logger)
        {
            // Handle folder-based GameFiles (the game folder itself IS the file)
            if (gameFile.IsFolder(game))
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
            else
            {
                var fullPath = gameFile.GetPath(game);

                if (!diskProvider.FolderExists(game.Path))
                {
                    logger.Warn("Game folder doesn't exist, removing the database entry only: {0}", game.Path);
                }
                else
                {
                    RecycledPathKind recycled;

                    try
                    {
                        recycled = GameFileRecycler.Recycle(diskProvider, recycleBinProvider, diskProvider.GetParentFolder(game.Path), fullPath, out _);
                    }
                    catch (Exception e)
                    {
                        logger.Log(DiskErrors.IsEnvironmental(e) ? LogLevel.Warn : LogLevel.Error, e, "Unable to delete game file");
                        throw new NzbDroneClientException(HttpStatusCode.Conflict, "Unable to delete game file: {0}", e.Message);
                    }

                    if (recycled == RecycledPathKind.Missing)
                    {
                        logger.Warn("Game file no longer exists on disk, removing the database entry only: {0}", fullPath);
                    }
                    else
                    {
                        logger.Info("Deleted game {0}: {1}", recycled == RecycledPathKind.Folder ? "folder" : "file", fullPath);
                    }
                }
            }
        }
    }
}
