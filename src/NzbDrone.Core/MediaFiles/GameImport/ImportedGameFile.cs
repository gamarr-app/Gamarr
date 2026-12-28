using System;
using System.IO;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport
{
    /// <summary>
    /// The record an approved import is stored as.
    /// </summary>
    public static class ImportedGameFile
    {
        public static GameFile ToGameFile(this LocalGame localGame)
        {
            var gameFile = new GameFile();
            gameFile.DateAdded = DateTime.UtcNow;
            gameFile.GameId = localGame.Game.Id;
            gameFile.Path = localGame.Path.CleanFilePath();
            gameFile.Quality = localGame.Quality;
            gameFile.Languages = localGame.Languages;
            gameFile.MediaInfo = localGame.MediaInfo;
            gameFile.Game = localGame.Game;
            gameFile.ReleaseGroup = localGame.ReleaseGroup;
            gameFile.GrabTitle = localGame.GrabTitle;
            gameFile.Edition = localGame.Edition;
            gameFile.GameVersion = localGame.GameVersion;

            return gameFile;
        }

        // For games, the path may be a folder - calculate size accordingly.
        // An archive-wrapped release is neither: Path is the archive, and
        // its compressed size would understate the file we actually import,
        // so take the uncompressed size the decision peek worked out.
        public static long GetImportSize(this LocalGame localGame, IDiskProvider diskProvider)
        {
            return localGame.ArchiveInspection != null
                ? localGame.Size
                : diskProvider.GetFileOrFolderSize(localGame.Path);
        }

        // The peek could only count the packed data of a file the
        // archive records no size for; what the extraction wrote is
        // the size, and the one every later upgrade compares on.
        public static void UseExtractedSize(GameFile gameFile, LocalGame localGame)
        {
            if (localGame.ArchiveInspection is { IsSizeEstimate: true, ExtractedSize: > 0 })
            {
                gameFile.Size = localGame.ArchiveInspection.ExtractedSize;
            }
        }

        // An existing-file import can BE the game folder (a PC
        // release imports at folder granularity); GetRelativePath
        // throws NotParentException on equal paths, so name the
        // folder the same way the mover and the scanner do.
        public static string GetExistingRelativePath(Game game, string path)
        {
            return game.Path.PathEquals(path)
                ? game.GetFolderRelativePath()
                : game.Path.GetRelativePath(path);
        }

        public static string GetOriginalFilePath(DownloadClientItem downloadClientItem, LocalGame localGame)
        {
            var path = GetOriginalFilePathForUnit(downloadClientItem, localGame);

            // Provenance for an archive-wrapped import: which entry of which
            // archive this game file came out of. It rides OriginalFilePath
            // rather than a new GameFile property because GameFile is
            // Dapper-mapped and a new column would need a migration.
            if (localGame.ArchiveInspection != null)
            {
                // Whole-archive mode has no single entry; "!*" records that the
                // whole thing came out of the archive at this path.
                var entryName = localGame.ArchiveInspection.ExtractWholeArchive
                    ? "*"
                    : localGame.ArchiveInspection.EntryName;

                return $"{path}!{entryName}";
            }

            return path;
        }

        private static string GetOriginalFilePathForUnit(DownloadClientItem downloadClientItem, LocalGame localGame)
        {
            var path = localGame.Path;

            if (downloadClientItem != null && !downloadClientItem.OutputPath.IsEmpty)
            {
                var outputDirectory = downloadClientItem.OutputPath.Directory.ToString();

                if (outputDirectory.IsParentPath(path))
                {
                    return outputDirectory.GetRelativePath(path);
                }
            }

            var folderGameInfo = localGame.FolderGameInfo;

            if (folderGameInfo != null)
            {
                var folderPath = path.GetAncestorPath(folderGameInfo.OriginalTitle);

                if (folderPath != null)
                {
                    return folderPath.GetParentPath().GetRelativePath(path);
                }
            }

            var parentPath = path.GetParentPath();
            var grandparentPath = parentPath.GetParentPath();

            if (grandparentPath != null)
            {
                return grandparentPath.GetRelativePath(path);
            }

            return Path.GetFileName(path);
        }
    }
}
