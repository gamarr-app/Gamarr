using System.Collections.Generic;
using System.IO;
using System.Linq;
using NzbDrone.Common.Disk;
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

            var wanted = Canonicalize(relativePath);

            return gameFiles.Any(f => f.Id != gameFile.Id &&
                                      f.RelativePath.IsNotNullOrWhiteSpace() &&
                                      Canonicalize(f.RelativePath).Equals(wanted, DiskProviderBase.PathStringComparison));
        }

        // PathEquals only accepts full paths and throws on any two relative
        // names that differ, so names inside a game folder are compared here by
        // the same rules: one Unicode form, one separator, the disk's casing.
        private static string Canonicalize(string relativePath)
        {
            return relativePath.Normalize()
                               .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
                               .Trim(Path.DirectorySeparatorChar);
        }
    }
}
