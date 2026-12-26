using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// PlayStation packages (.pkg). Unlike the files of a dumped game
    /// (<see cref="GameFileSet"/>), each package is installed on its own, so a
    /// release holding the game beside its DLC and update packages is several
    /// units: the base package, and add-ons kept under DLC/ and Updates/. What a
    /// package is comes from the folder it sits in, else from its name.
    /// </summary>
    public static class ConsolePackages
    {
        public const string Extension = ".pkg";

        private static readonly Regex DlcFolderRegex = new (@"^dlcs?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "Update", "Updates", "Patch", "update_1.7.1", "Update v1.05". Nothing
        // else after the word: "Patch.Quest.v1.0" is a release of a game.
        private static readonly Regex UpdateFolderRegex = new (@"^(?:updates?|patch(?:es)?|hotfix(?:es)?)(?:[\s._-]*v?[\s._-]?\d+(?:[._]\d+)*)?$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The game rebuilt for older firmware, in a folder per firmware version
        // ("Backports/", "Backport 4.03/"). Optional, and never the game.
        private static readonly Regex BackportFolderRegex = new (@"^back[\s._-]?ports?(?=[\s._\-(\[]|$)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The licences some PlayStation packages need to run.
        private static readonly HashSet<string> LicenceExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            ".edat",
            ".rap",
            ".rif"
        };

        public static bool IsPackage(string path)
        {
            return string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase);
        }

        public static bool AppliesTo(Game game)
        {
            return game != null && GamePlatform.IsPlayStationFamily(game.Platform);
        }

        public static bool IsInBackportFolder(string relativePath)
        {
            return Split(relativePath).SkipLast(1).Any(BackportFolderRegex.IsMatch);
        }

        /// <summary>
        /// A backport in a PlayStation game's folder: never one of its game files.
        /// </summary>
        public static bool IsBackport(Game game, string relativePath)
        {
            return AppliesTo(game) && IsInBackportFolder(relativePath);
        }

        /// <summary>
        /// DLC or update when the file sits in such a folder ("DLC/x.pkg",
        /// "DLC/&lt;name&gt;/x.pkg"), else null.
        /// </summary>
        public static ReleaseContentType? GetFolderRole(string path)
        {
            var segments = Split(path);
            var index = FindUnitFolder(segments);

            if (index < 0)
            {
                return null;
            }

            return DlcFolderRegex.IsMatch(segments[index]) ? ReleaseContentType.DlcOnly : ReleaseContentType.UpdateOnly;
        }

        /// <summary>
        /// What a package is. A file beside the DLC or update folders is at the
        /// root of its release, so it is the base game unless its own name says
        /// otherwise, whatever the folders above the release are called. Null
        /// when neither folders nor file name say anything.
        /// </summary>
        /// <param name="path">The package.</param>
        /// <param name="siblingFolders">The names of the folders beside it.</param>
        public static ReleaseContentType? GetRole(string path, IEnumerable<string> siblingFolders)
        {
            if (siblingFolders.Any(IsUnitFolder))
            {
                return GetNameRole(path) ?? ReleaseContentType.BaseGame;
            }

            return GetFolderRole(path) ?? GetNameRole(path);
        }

        /// <summary>
        /// A package that is a DLC or an update by its folder or its name.
        /// </summary>
        public static bool IsAddOnPackage(string path)
        {
            return IsPackage(path) && (GetFolderRole(path) ?? GetNameRole(path)) != null;
        }

        /// <summary>
        /// Whether a release has to be imported unit by unit: it holds packages,
        /// and either tells add-ons apart from the game or has backports to
        /// leave out. Packages that nothing tells apart stay one release.
        /// </summary>
        /// <param name="relativePaths">The files of a release folder or an archive.</param>
        public static bool NeedsSplit(IEnumerable<string> relativePaths)
        {
            var all = relativePaths.ToList();
            var release = all.Where(p => !GameArchiveFiles.IsReleaseExtra(p)).ToList();
            var packages = release.Where(IsPackage).ToList();

            // A dumped game keeps packages among its own files.
            if (!packages.Any() || GameFileSet.IsOneGame(release))
            {
                return false;
            }

            return all.Any(IsInBackportFolder) ||
                   release.Any(p => (IsPackage(p) || GameArchiveFiles.IsArchiveFile(p)) && GetFolderRole(p) != null) ||
                   (packages.Count > 1 && packages.Any(IsAddOnPackage));
        }

        /// <summary>
        /// Whether a file of a release that <see cref="NeedsSplit"/> is imported:
        /// a package, or an archive in a DLC or update folder. Anything else
        /// stays where it is.
        /// </summary>
        public static bool IsUnit(string relativePath)
        {
            return !GameArchiveFiles.IsReleaseExtra(relativePath) &&
                   (IsPackage(relativePath) || (GameArchiveFiles.IsArchiveFile(relativePath) && GetFolderRole(relativePath) != null));
        }

        /// <summary>
        /// The import units of a release folder, or null when the folder is not
        /// a package release that has to be split.
        /// </summary>
        public static List<string> GetUnits(Game game, string folder, IEnumerable<string> files)
        {
            if (!AppliesTo(game))
            {
                return null;
            }

            var candidates = files.ToList();

            if (!NeedsSplit(candidates.Select(f => folder.GetRelativePath(f))))
            {
                return null;
            }

            return candidates.Where(f => IsUnit(folder.GetRelativePath(f))).ToList();
        }

        /// <summary>
        /// Where a DLC or update package lands: under its unit folder, by the
        /// name it already has (no naming format token tells packages apart).
        /// Null for anything that is not one.
        /// </summary>
        public static string GetUnitDestination(LocalGame localGame)
        {
            if (localGame.ImportSubfolder.IsNullOrWhiteSpace() || !AppliesTo(localGame.Game))
            {
                return null;
            }

            var source = localGame.ArchiveInspection?.EntryName ?? localGame.Path;

            if (!IsPackage(source))
            {
                return null;
            }

            var unitFolder = Split(localGame.ImportSubfolder)[0];
            var segments = Split(source);
            var index = FindUnitFolder(segments);
            var below = index < 0 ? Array.Empty<string>() : segments.Skip(index + 1).ToArray();

            // An archive entry key is not to be trusted with a path.
            if (below.Length == 0 || below.Any(s => s == "." || s == ".." || s.Contains(':')))
            {
                below = new[] { segments[^1] };
            }

            return Path.Combine(localGame.Game.Path, unitFolder, Path.Combine(below));
        }

        /// <summary>
        /// Whether a release folder still holds files that an import leaves
        /// behind on purpose and that must not go with the folder.
        /// </summary>
        public static bool HasFilesToKeep(Game game, string folder, IEnumerable<string> files)
        {
            return AppliesTo(game) &&
                   files.Any(f => LicenceExtensions.Contains(Path.GetExtension(f)) || IsInBackportFolder(folder.GetRelativePath(f)));
        }

        private static ReleaseContentType? GetNameRole(string path)
        {
            var type = ContentTypeParser.ParseContentType(Path.GetFileNameWithoutExtension(path));

            if (!type.RequiresBaseGame())
            {
                return null;
            }

            return type.OccupiesDlcSlot() ? ReleaseContentType.DlcOnly : ReleaseContentType.UpdateOnly;
        }

        private static bool IsUnitFolder(string name)
        {
            return DlcFolderRegex.IsMatch(name) || UpdateFolderRegex.IsMatch(name);
        }

        // Only the two folders right above a file count.
        private static int FindUnitFolder(string[] segments)
        {
            for (var i = segments.Length - 2; i >= Math.Max(segments.Length - 3, 0); i--)
            {
                if (IsUnitFolder(segments[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        private static string[] Split(string path)
        {
            return path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
