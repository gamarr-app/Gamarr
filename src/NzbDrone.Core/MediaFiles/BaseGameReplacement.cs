using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// What keeps the replacing of a base game from deleting more than the base:
    /// the incoming files, and the updates and DLC kept in the same folder.
    /// </summary>
    internal static class BaseGameReplacement
    {
        /// <summary>
        /// Recycling the existing file or folder must not take the incoming one
        /// with it. Reached through another path (a share vs its mapped drive, a
        /// bind mount) the import can BE the existing file, or sit inside the game
        /// folder, without any string saying so.
        /// </summary>
        public static void EnsureImportSurvives(IDiskProvider diskProvider, LocalGame localGame, GameFile existingFile)
        {
            var replaced = existingFile.IsFolder(localGame.Game) ? localGame.Game.Path : existingFile.GetPath(localGame.Game);

            if (IsSameOrInside(diskProvider, localGame.Path, replaced))
            {
                throw new SameFileOnDiskException($"Import source '{localGame.Path}' is the existing game file '{replaced}' (or inside it) reached through a different path, for example a network share and the drive mapped to it. Not replacing it, as that would delete the file being imported. Import it from its library path instead, or rescan the game.");
            }
        }

        /// <summary>
        /// Recycles the base of a game whose file record is the game folder itself.
        /// </summary>
        public static void RecycleBaseFolder(IDiskProvider diskProvider, IRecycleBinProvider recycleBinProvider, string gamePath, Logger logger)
        {
            if (diskProvider.FolderExists(gamePath) &&
                diskProvider.GetFiles(gamePath, true).Any())
            {
                logger.Debug("Removing existing game folder contents: {0}", gamePath);
                RecycleBaseContent(diskProvider, recycleBinProvider, gamePath, logger);
            }
            else
            {
                logger.Warn("Existing game folder empty or missing: {0}", gamePath);
            }
        }

        // The game folder holds the base AND, by layout, every imported update
        // and DLC unit under Updates/ and DLC/, each its own record. Replacing
        // the base must recycle only the base content, so those two subtrees
        // are left where they are (#275).
        public static void RecycleBaseContent(IDiskProvider diskProvider, IRecycleBinProvider recycleBinProvider, string gamePath, Logger logger)
        {
            // Matched on the names listed rather than asked for by path, which a
            // disk that ignores case answers for any spelling
            var directories = diskProvider.GetDirectories(gamePath).ToList();
            var componentFolders = directories.Where(d => GameFileUnit.IsUnitFolderName(Path.GetFileName(d))).ToList();

            if (componentFolders.Empty())
            {
                recycleBinProvider.DeleteFolder(gamePath);
                return;
            }

            logger.Debug("Keeping component folders while replacing the base: {0}", string.Join(", ", componentFolders));

            var binSubfolder = Path.GetFileName(gamePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

            foreach (var dir in directories)
            {
                if (!componentFolders.Contains(dir))
                {
                    recycleBinProvider.DeleteFolder(dir);
                }
            }

            foreach (var file in diskProvider.GetFiles(gamePath, false).ToList())
            {
                recycleBinProvider.DeleteFile(file, binSubfolder);
            }
        }

        private static bool IsSameOrInside(IDiskProvider diskProvider, string path, string folder)
        {
            if (path.IsNullOrWhiteSpace() || folder.IsNullOrWhiteSpace())
            {
                return false;
            }

            for (var current = path; current.IsNotNullOrWhiteSpace(); current = Path.GetDirectoryName(current))
            {
                if (diskProvider.IsSameFile(current, folder))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
