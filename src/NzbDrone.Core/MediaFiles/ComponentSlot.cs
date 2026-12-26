using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// The slot an add-on release (<see cref="LocalGame.IsComponentRelease"/>:
    /// DLC, season pass, update) fills beside the base game. The mover, which
    /// picks the subfolder, and the import decision, which looks for what is
    /// already there, both ask here.
    /// </summary>
    public static class ComponentSlot
    {
        /// <summary>
        /// Where the release lands under the game folder: "DLC/&lt;release
        /// name&gt;" or "Updates/&lt;version&gt;".
        /// </summary>
        public static string GetImportSubfolder(LocalGame localGame)
        {
            return localGame.ContentType.OccupiesDlcSlot()
                ? Path.Combine(GameFileUnit.DlcFolder, GetDlcFolderName(localGame))
                : Path.Combine(GameFileUnit.UpdatesFolder, GetUpdateFolderName(localGame));
        }

        /// <summary>
        /// The file already imported into the slot the release would fill, or
        /// null when the slot is empty. <paramref name="gameFiles"/> and
        /// <paramref name="getComponents"/> are the game's own.
        /// </summary>
        public static GameFile FindInstalledFile(LocalGame localGame, List<GameFile> gameFiles, Func<List<GameComponent>> getComponents)
        {
            return localGame.ContentType.OccupiesDlcSlot()
                ? FindDlcFile(localGame, gameFiles, getComponents)
                : FindUpdateFile(localGame, gameFiles);
        }

        /// <summary>
        /// A title or folder name reduced to what two spellings of it share.
        /// </summary>
        public static string StripNonAlphanumeric(string value)
        {
            return new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        /// <summary>
        /// The DLC file already imported for the DLC this release carries — not
        /// the base game file. DLC imports land in "DLC/&lt;release name&gt;"
        /// and are linked to their component slot by GameComponentService on
        /// import, so match the slot first and fall back to the subfolder name
        /// for files an older database never linked.
        /// </summary>
        private static GameFile FindDlcFile(LocalGame localGame, List<GameFile> gameFiles, Func<List<GameComponent>> getComponents)
        {
            var files = GetComponentFiles(gameFiles, GameFileUnit.DlcFolder);

            if (!files.Any())
            {
                return null;
            }

            var releaseName = GetReleaseName(localGame);

            var matchingSlotIds = (getComponents() ?? new List<GameComponent>())
                .Where(c => c.Id > 0 &&
                            c.ComponentType == GameComponentType.Dlc &&
                            GameComponentMatcher.DlcNamesMatch(releaseName, c.Title, localGame.Game.Title))
                .Select(c => c.Id)
                .ToHashSet();

            return files.FirstOrDefault(f => matchingSlotIds.Contains(f.ComponentId)) ??
                   files.FirstOrDefault(f => SubfolderMatches(f.RelativePath, GameFileUnit.DlcFolder, releaseName));
        }

        /// <summary>
        /// The update file already imported for the same version. Update imports
        /// are keyed by their version ("Updates/v1.5"), so a different version is
        /// a different slot and has nothing on disk to upgrade.
        /// </summary>
        private static GameFile FindUpdateFile(LocalGame localGame, List<GameFile> gameFiles)
        {
            var files = GetComponentFiles(gameFiles, GameFileUnit.UpdatesFolder);

            if (!files.Any())
            {
                return null;
            }

            var newVersion = localGame.GameVersion;

            // An unversioned update release can't be tied to a version slot, so
            // the folder name is the only identifier it has.
            if (newVersion?.HasValue != true)
            {
                return files.FirstOrDefault(f => SubfolderMatches(f.RelativePath, GameFileUnit.UpdatesFolder, GetReleaseName(localGame)));
            }

            return files.FirstOrDefault(f => f.GameVersion?.HasValue == true && f.GameVersion.CompareTo(newVersion) == 0) ??
                   files.FirstOrDefault(f => GameVersion.Parse(GameFileUnit.GetUnitName(f.RelativePath, GameFileUnit.UpdatesFolder)).CompareTo(newVersion) == 0);
        }

        private static List<GameFile> GetComponentFiles(List<GameFile> gameFiles, string folder)
        {
            return (gameFiles ?? new List<GameFile>())
                .Where(f => f.Quality != null && GameFileUnit.GetUnitName(f.RelativePath, folder).IsNotNullOrWhiteSpace())
                .ToList();
        }

        private static string GetUpdateFolderName(LocalGame localGame)
        {
            var version = localGame.GameVersion;

            if (version?.HasValue == true)
            {
                return GameFileUnit.VersionFolderName(version);
            }

            return "v-unknown-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        }

        // The release's own folder/file name is the most honest identifier
        // for a DLC until metadata-driven DLC components exist (#149).
        private static string GetPathName(LocalGame localGame)
        {
            // A package out of an archive is named by its entry, not by the
            // archive all its siblings share.
            var entry = localGame.ArchiveInspection?.EntryName;
            var path = ConsolePackages.IsPackage(entry) ? entry.Replace('\\', '/') : localGame.Path;

            return Path.GetFileName(path?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) ?? string.Empty);
        }

        private static string GetDlcFolderName(LocalGame localGame)
        {
            var name = GetPathName(localGame);

            return name.IsNotNullOrWhiteSpace() ? name : "dlc-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        }

        // The name GetDlcFolderName gave the subfolder of an earlier import.
        private static string GetReleaseName(LocalGame localGame)
        {
            var name = GetPathName(localGame);

            return name.IsNotNullOrWhiteSpace() ? name : localGame.FileGameInfo?.ReleaseTitle;
        }

        private static bool SubfolderMatches(string relativePath, string folder, string releaseName)
        {
            var subfolder = StripNonAlphanumeric(GameFileUnit.GetUnitName(relativePath, folder));
            var clean = StripNonAlphanumeric(releaseName ?? string.Empty);

            return subfolder.IsNotNullOrWhiteSpace() &&
                   clean.IsNotNullOrWhiteSpace() &&
                   (subfolder.Contains(clean) || clean.Contains(subfolder));
        }
    }
}
