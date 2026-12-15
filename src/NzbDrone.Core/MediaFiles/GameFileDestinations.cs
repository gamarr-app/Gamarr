using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// The one definition of "this name is already taken" for files of a
    /// game, shared by import, rename and the rename preview. Two files of the
    /// same game must never end up at one destination: the second transfer
    /// would replace the first, or leave the first row pointing at the second
    /// file's bytes.
    /// </summary>
    public static class GameFileDestinations
    {
        /// <summary>
        /// True when a record other than <paramref name="gameFile"/> already
        /// holds <paramref name="relativePath"/>. A new file has Id 0, which no
        /// stored row has, so every stored row counts as "another" for it.
        /// </summary>
        public static bool IsHeldByAnotherFile(IEnumerable<GameFile> gameFiles, GameFile gameFile, string relativePath)
        {
            if (gameFiles == null || relativePath.IsNullOrWhiteSpace())
            {
                return false;
            }

            return gameFiles.Any(f => f.Id != gameFile.Id &&
                                      f.RelativePath.IsNotNullOrWhiteSpace() &&
                                      f.RelativePath.PathEquals(relativePath));
        }
    }
}
