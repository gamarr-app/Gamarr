using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NzbDrone.Core.Download;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// An archive holding a package release (<see cref="ConsolePackages"/>) is
    /// imported like the folder it unpacks to: each package on its own,
    /// extracted to its place. The manual import listing still shows the one
    /// archive; it is split when it is imported.
    /// </summary>
    public static class PackageArchiveSplit
    {
        /// <summary>
        /// The packages of a whole-archive inspection, one extractable entry
        /// each, or null when the archive is not a package release to split.
        /// </summary>
        public static List<GameArchiveInspection> FindPackages(GameArchiveInspection inspection)
        {
            var sizes = inspection.EntrySizes;

            if (!ConsolePackages.NeedsSplit(sizes.Keys))
            {
                return null;
            }

            // An archive inside the archive cannot be extracted; it stays in it.
            return sizes.Keys
                .Where(k => ConsolePackages.IsUnit(k) && ConsolePackages.IsPackage(k))
                .Select(k => new GameArchiveInspection
                {
                    ArchivePath = inspection.ArchivePath,
                    Volumes = inspection.Volumes,
                    EntryName = k,
                    EntrySize = sizes[k],
                    IsSizeEstimate = inspection.IsSizeEstimate
                })
                .ToList();
        }

        // An archive of packages was judged as one unit; each package is judged
        // again on its own before it is imported.
        public static List<ImportDecision> Redecide(List<ImportDecision> decisions, IMakeImportDecision importDecisionMaker, DownloadClientItem downloadClientItem)
        {
            return decisions.SelectMany(decision => Split(decision.LocalGame) is { } units
                    ? units.Select(unit => importDecisionMaker.GetDecision(unit, downloadClientItem))
                    : new[] { decision })
                .ToList();
        }

        /// <summary>
        /// One import unit per package of the archive, or null when the unit is
        /// imported as it is.
        /// </summary>
        public static List<LocalGame> Split(LocalGame localGame)
        {
            var packages = localGame?.ArchiveInspection?.Packages;

            // A file already in the game folder is recorded, never extracted.
            if (packages == null || !packages.Any() || localGame.ExistingFile)
            {
                return null;
            }

            var entries = localGame.ArchiveInspection.EntrySizes.Keys.Select(Normalize).ToList();

            return packages.Select(p => CreateUnit(localGame, p, entries, packages.Count)).ToList();
        }

        private static LocalGame CreateUnit(LocalGame release, GameArchiveInspection package, List<string> entries, int count)
        {
            var entry = Normalize(package.EntryName);
            var fileGameInfo = Parser.Parser.ParseGameTitle(Path.GetFileName(entry)) ?? new ParsedGameInfo();
            var role = ConsolePackages.GetRole(entry, GetSiblingFolders(entries, entry));

            // The release's version is the game's; an add-on has only its own.
            if ((role == null || role == ReleaseContentType.BaseGame) && fileGameInfo.GameVersion?.HasValue != true)
            {
                fileGameInfo.GameVersion = release.FileGameInfo?.GameVersion ?? fileGameInfo.GameVersion;
            }

            return new LocalGame
            {
                Game = release.Game,
                Path = release.Path,
                Size = package.EntrySize,
                ArchiveInspection = package,
                PackageContentType = role,
                FileGameInfo = fileGameInfo,
                FolderGameInfo = release.FolderGameInfo ?? release.FileGameInfo,
                DownloadClientGameInfo = release.DownloadClientGameInfo,
                DownloadItem = release.DownloadItem,
                Release = release.Release,
                Quality = release.Quality,
                Languages = release.Languages,
                IndexerFlags = release.IndexerFlags,
                MediaInfo = release.MediaInfo,
                ReleaseGroup = release.ReleaseGroup,
                Edition = release.Edition,
                SceneName = release.SceneName,
                SceneSource = release.SceneSource,
                CustomFormats = release.CustomFormats,
                CustomFormatScore = release.CustomFormatScore,
                OtherVideoFiles = count > 1
            };
        }

        private static IEnumerable<string> GetSiblingFolders(List<string> entries, string entry)
        {
            var folder = entry.Substring(0, entry.LastIndexOf('/') + 1);

            return entries
                .Where(e => e.StartsWith(folder, StringComparison.Ordinal))
                .Select(e => e.Substring(folder.Length).Split('/'))
                .Where(parts => parts.Length > 1)
                .Select(parts => parts[0]);
        }

        private static string Normalize(string entryKey)
        {
            return entryKey.Replace('\\', '/');
        }
    }
}
