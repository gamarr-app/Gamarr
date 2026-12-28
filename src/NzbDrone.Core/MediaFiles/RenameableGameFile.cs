using NzbDrone.Common.Disk;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// Which records stand for one file the naming format can rename.
    /// </summary>
    internal static class RenameableGameFile
    {
        public static bool IsSingleFile(IDiskProvider diskProvider, Game game, GameFile gameFile)
        {
            // Skip folder-based GameFiles (they represent the game folder itself)
            if (gameFile.IsFolder(game) || !gameFile.HasRenameableExtension())
            {
                return false;
            }

            // Component subfolder units (Updates/<version>, DLC/<name>)
            // are directories too; an extension-less folder name crashed
            // BuildFilePath's extension check (Sentry 7649288954).
            return !diskProvider.FolderExists(gameFile.GetPath(game));
        }
    }
}
