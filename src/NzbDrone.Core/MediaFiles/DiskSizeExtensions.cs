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
    }
}
