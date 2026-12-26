using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// Which part of a game a stored file is. The import layout puts updates
    /// under "Updates/&lt;version&gt;" and DLC under "DLC/&lt;name&gt;"; a
    /// folder-granularity release is the game folder itself and has an empty
    /// RelativePath, so anything that is neither an update nor a DLC is the
    /// base game. The two folder names are matched in any case.
    ///
    /// This used to be reimplemented in every caller that needed it, which is
    /// how "is the base game on disk?" ended up being answered by the game's
    /// GameFileId pointer in one place and by the files in another (#216).
    /// Keep the classification here.
    /// </summary>
    public static class GameFileUnit
    {
        public const string UpdatesFolder = "Updates";
        public const string DlcFolder = "DLC";

        public static bool IsUpdate(GameFile file)
        {
            return HasPrefix(file, UpdatesFolder + "/");
        }

        public static bool IsDlc(GameFile file)
        {
            return HasPrefix(file, DlcFolder + "/");
        }

        public static bool IsBase(GameFile file)
        {
            return file != null && !IsUpdate(file) && !IsDlc(file);
        }

        /// <summary>
        /// True for the two folders updates and DLC are kept in. A disk that
        /// ignores case holds only one "updates"/"Updates", and on one that
        /// does not, keeping the user's "updates" beats deleting it.
        /// </summary>
        public static bool IsUnitFolderName(string name)
        {
            return UpdatesFolder.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                   DlcFolder.Equals(name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The name of the update or DLC unit a path belongs to: its first
        /// segment under <paramref name="folder"/> (<see cref="UpdatesFolder"/>
        /// or <see cref="DlcFolder"/>), or empty when the path is not under that
        /// folder. A folder-granularity release has an empty RelativePath, so
        /// the null guard is load-bearing.
        /// </summary>
        public static string GetUnitName(string relativePath, string folder)
        {
            if (relativePath.IsNullOrWhiteSpace())
            {
                return string.Empty;
            }

            var prefix = folder + "/";
            var normalized = relativePath.Replace('\\', '/');

            return normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? normalized.Substring(prefix.Length).Split('/')[0] : string.Empty;
        }

        /// <summary>
        /// True when the game has a base game file recorded, whatever its
        /// primary GameFileId happens to point at. This is the question the
        /// decision engine actually wants to ask about an update/DLC release:
        /// the pointer can be 0 while a base file row already exists (mid-import)
        /// or point at a unit other than the base.
        /// </summary>
        public static bool HasBaseOnDisk(IEnumerable<GameFile> files)
        {
            return files?.Any(IsBase) == true;
        }

        /// <summary>
        /// The record a base release is compared with, or null when no base is
        /// recorded. Game.GameFile is only the primary pointer, and can sit on an
        /// update or DLC imported before any base.
        /// </summary>
        public static GameFile BaseFile(Game game, IMediaFileService mediaFileService)
        {
            var primary = game.GameFile;

            if (primary == null || IsBase(primary))
            {
                return primary;
            }

            return mediaFileService.GetFilesByGame(game.Id)?
                                   .Where(IsBase)
                                   .OrderByDescending(f => f.IsFolder(game))
                                   .ThenByDescending(f => f.Size)
                                   .FirstOrDefault();
        }

        /// <summary>
        /// The version a game has on disk: the highest across ALL of its files,
        /// not the primary's. Update releases import alongside the base (#149
        /// phase 0), so the base's version alone would grab and accept an update
        /// that is already imported.
        /// </summary>
        public static GameVersion HighestVersion(IEnumerable<GameFile> files, GameVersion primaryVersion)
        {
            return files.Select(f => f.GameVersion)
                        .Append(primaryVersion)
                        .Where(v => v?.HasValue == true)
                        .OrderByDescending(v => v)
                        .FirstOrDefault();
        }

        /// <summary>
        /// The folder an update is stored in under <see cref="UpdatesFolder"/>:
        /// "v1.5" or "Build 12345" made filesystem safe.
        /// </summary>
        public static string VersionFolderName(GameVersion version)
        {
            return version.ToString().Replace(' ', '-');
        }

        /// <summary>
        /// SQL twin of <see cref="IsBase"/> for a GameFiles row aliased
        /// <paramref name="alias"/>: not under "Updates/" or "DLC/", with an
        /// empty or NULL RelativePath (folder-granularity release) still base.
        /// Keep in step with the C# classification above. Lowercased because
        /// LIKE ignores case on SQLite but not on PostgreSQL.
        /// </summary>
        public static string BaseFileSqlPredicate(string alias)
        {
            var path = $"LOWER(COALESCE(REPLACE(\"{alias}\".\"RelativePath\", '\\', '/'), ''))";

            return $"({path} NOT LIKE 'updates/%' AND {path} NOT LIKE 'dlc/%')";
        }

        /// <summary>
        /// True for the slots a base game file is linked to: the base one, or the
        /// No-Intro retail release it was matched to. Every other slot is an
        /// update, a DLC or another add-on.
        /// </summary>
        public static bool IsBaseSlot(GameComponentType type)
        {
            return type is GameComponentType.Base or GameComponentType.NoIntroRetailRom;
        }

        /// <summary>
        /// SQL condition for a GameFiles row aliased <paramref name="alias"/> that
        /// is not linked to an add-on slot. Keep in step with <see cref="IsBaseSlot"/>.
        /// </summary>
        public static string NotInAddOnSlotSqlPredicate(string alias)
        {
            return $"NOT EXISTS (SELECT 1 FROM \"GameComponents\" WHERE \"GameComponents\".\"Id\" = \"{alias}\".\"ComponentId\" " +
                   $"AND \"GameComponents\".\"ComponentType\" NOT IN ({(int)GameComponentType.Base}, {(int)GameComponentType.NoIntroRetailRom}))";
        }

        private static bool HasPrefix(GameFile file, string prefix)
        {
            return file?.RelativePath.IsNotNullOrWhiteSpace() == true &&
                   file.RelativePath.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
    }
}
