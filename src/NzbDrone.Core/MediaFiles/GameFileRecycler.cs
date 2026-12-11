using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.MediaFiles
{
    public enum RecycledPathKind
    {
        /// <summary>Nothing was at the path, so nothing was recycled.</summary>
        Missing = 0,
        File = 1,
        Folder = 2
    }

    /// <summary>
    /// Sends what a stored game file points at to the recycle bin. A record
    /// that is not the game folder itself can point at a file, or at a
    /// directory (an update or DLC imported as a folder: Updates/&lt;version&gt;,
    /// DLC/&lt;name&gt;), and FileExists is false for a directory. Every caller
    /// that recycled "the file" with a FileExists test alone deleted its row and
    /// left the folder on disk, where the next rescan adopted it again
    /// (gamarr-app/Gamarr#215), so the file-or-folder choice lives here.
    /// </summary>
    public static class GameFileRecycler
    {
        /// <param name="diskProvider">Used to tell a file from a folder at <paramref name="path"/>.</param>
        /// <param name="recycleBinProvider">Receives the file or folder.</param>
        /// <param name="rootFolder">The game's root folder; the recycle bin mirrors the file's
        /// folder relative to it.</param>
        /// <param name="path">The full path the stored record points at.</param>
        /// <param name="recycleBinPath">Where a recycled file went, or null (a folder or nothing).</param>
        public static RecycledPathKind Recycle(IDiskProvider diskProvider, IRecycleBinProvider recycleBinProvider, string rootFolder, string path, out string recycleBinPath)
        {
            recycleBinPath = null;

            if (diskProvider.FileExists(path))
            {
                var subfolder = rootFolder.GetRelativePathOrEmpty(diskProvider.GetParentFolder(path));

                recycleBinPath = recycleBinProvider.DeleteFile(path, subfolder);

                return RecycledPathKind.File;
            }

            if (diskProvider.FolderExists(path))
            {
                recycleBinProvider.DeleteFolder(path);

                return RecycledPathKind.Folder;
            }

            return RecycledPathKind.Missing;
        }
    }
}
