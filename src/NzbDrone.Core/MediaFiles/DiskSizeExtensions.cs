using System;
using System.IO;
using NzbDrone.Common.Disk;

namespace NzbDrone.Core.MediaFiles
{
    public static class DiskSizeExtensions
    {
        // A game, and so what is imported, can be a folder; GetFileSize throws
        // FileNotFoundException for one.
        public static long GetFileOrFolderSize(this IDiskProvider diskProvider, string path)
        {
            return diskProvider.FolderExists(path)
                ? diskProvider.GetFolderSize(path)
                : diskProvider.GetFileSize(path);
        }

        // False for a file that is gone since it was listed. Anything else that
        // stops it being read still throws.
        public static bool TryGetFileSize(this IDiskProvider diskProvider, string path, out long size)
        {
            try
            {
                size = diskProvider.GetFileSize(path);
                return true;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                size = 0;
                return false;
            }
        }
    }
}
