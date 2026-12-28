using System.Collections.Generic;
using System.IO;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// Where recycled files go: the configured recycle bin, or else a .recycle
    /// folder in each root folder.
    /// </summary>
    internal static class RecycleBinLocations
    {
        // Null means there is nowhere to recycle to, so the delete is permanent.
        public static string ForPath(IConfigService configService, IRootFolderService rootFolderService, string path)
        {
            if (!configService.RecycleBinEnabled)
            {
                return null;
            }

            var recyclingBin = configService.RecycleBin;

            if (recyclingBin.IsNotNullOrWhiteSpace())
            {
                return recyclingBin;
            }

            // Derive a .recycle folder from the file's root folder
            var rootFolderPath = rootFolderService.GetBestRootFolderPath(path);

            if (rootFolderPath.IsNotNullOrWhiteSpace())
            {
                return Path.Combine(rootFolderPath, ".recycle");
            }

            return null;
        }

        public static List<string> All(IConfigService configService, IRootFolderService rootFolderService)
        {
            var paths = new List<string>();

            if (!configService.RecycleBinEnabled)
            {
                return paths;
            }

            var globalBin = configService.RecycleBin;

            if (globalBin.IsNotNullOrWhiteSpace())
            {
                paths.Add(globalBin);
            }
            else
            {
                foreach (var rootFolder in rootFolderService.All())
                {
                    paths.Add(Path.Combine(rootFolder.Path, ".recycle"));
                }
            }

            return paths;
        }

        public static void EnsureExists(IDiskProvider diskProvider, string recyclingBin, Logger logger)
        {
            if (!diskProvider.FolderExists(recyclingBin))
            {
                try
                {
                    diskProvider.CreateFolder(recyclingBin);
                }
                catch (IOException e)
                {
                    logger.Error(e, "Unable to create the recycling bin folder '{0}'", recyclingBin);
                    throw new RecycleBinException($"Unable to create the recycling bin folder '{recyclingBin}'", e);
                }
            }
        }

        public static string GetFreeFolderDestination(IDiskProvider diskProvider, string recyclingBin, string folderName)
        {
            var destination = Path.Combine(recyclingBin, folderName);

            // Never merge into an earlier recycle of the same folder:
            // TransferFolder overwrites same-named files, so a second
            // replacement of one game would destroy the copy the first one
            // kept (#275). Same suffix scheme DeleteFile uses.
            var index = 1;
            while (diskProvider.FolderExists(destination) || diskProvider.FileExists(destination))
            {
                index++;
                destination = Path.Combine(recyclingBin, folderName + "_" + index);
            }

            return destination;
        }
    }
}
