using System.Collections.Generic;
using System.IO;
using NzbDrone.Common.Disk;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.HealthCheck
{
    public static class RootFolderRecycleBins
    {
        // The paths that would stop RecycleBinProvider's '.recycle' fallback from being written.
        public static List<string> Unwritable(IEnumerable<RootFolder> rootFolders, IDiskProvider diskProvider)
        {
            var unwritablePaths = new List<string>();

            foreach (var rootFolder in rootFolders)
            {
                // A missing root folder is RootFolderCheck's job to report.
                if (!diskProvider.FolderExists(rootFolder.Path))
                {
                    continue;
                }

                var fallbackPath = Path.Combine(rootFolder.Path, ".recycle");

                if (diskProvider.FolderExists(fallbackPath))
                {
                    if (!diskProvider.FolderWritable(fallbackPath))
                    {
                        unwritablePaths.Add(fallbackPath);
                    }
                }
                else if (!diskProvider.FolderWritable(rootFolder.Path))
                {
                    // The provider would have to create '.recycle' here and cannot.
                    unwritablePaths.Add(rootFolder.Path);
                }
            }

            return unwritablePaths;
        }
    }
}
