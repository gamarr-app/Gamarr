using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;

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

        // The single guard against two files of one game sharing a destination,
        // for every way a file gets there: import (move, copy, script, archive
        // entry) and rename. The disk transfer refuses an existing target on its
        // own, but an archive entry is extracted over whatever is there, and a
        // tracked file whose bytes are gone from disk would otherwise be given a
        // different file's name.
        public static void EnsureFree(IDiskProvider diskProvider, IMediaFileService mediaFileService, GameFile gameFile, Game game, string sourcePath, string destinationFilePath, string destinationRelativePath)
        {
            // A rename that only changes case reaches the same file on a
            // case-insensitive disk; it is the file itself, not a second one.
            var isSameFile = sourcePath.PathEquals(destinationFilePath, StringComparison.InvariantCultureIgnoreCase);

            if (!isSameFile && diskProvider.FileExists(destinationFilePath))
            {
                throw new DestinationAlreadyExistsException($"Destination {destinationFilePath} already exists.");
            }

            if (IsHeldByAnotherFile(mediaFileService.GetFilesByGame(game.Id), gameFile, destinationRelativePath))
            {
                throw new DestinationAlreadyExistsException($"Destination {destinationFilePath} already belongs to another file of {game.Title}.");
            }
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
