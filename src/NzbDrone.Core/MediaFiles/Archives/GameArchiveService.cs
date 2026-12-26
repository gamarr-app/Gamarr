using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.Archives
{
    public interface IGameArchiveService
    {
        /// <summary>
        /// Peek at an import unit. Returns null when it should be imported as it
        /// is, which is the overwhelmingly common case.
        /// </summary>
        /// <param name="path">The import unit: a loose file or a release folder.</param>
        /// <param name="allowWholeArchive">
        /// When true, an archive that holds no single extractable ROM entry, or
        /// is a dumped game or disc set, is reported in whole-archive mode
        /// instead of being refused.
        /// The caller owns that decision because it depends on the game's
        /// platform, which this service deliberately knows nothing about.
        /// </param>
        /// <exception cref="GameArchiveExtractionException">
        /// The unit is a multi-volume archive that cannot be imported (a volume
        /// is missing, it is password protected or damaged, it holds nothing
        /// that can be extracted), or a loose archive file that cannot be read.
        /// The message names the file and says why, and is fit to show the user.
        /// </exception>
        GameArchiveInspection InspectImportUnit(string path, bool allowWholeArchive = false);

        /// <summary>
        /// Why importing this unit as it stands would put something in the game
        /// folder that cannot be played, or null when it would not. Archives are
        /// never a console game file: an archive path that was not inspected for
        /// extraction would be copied across as a .7z, and so would the archives
        /// of a console release folder. PC folders carry archives as ordinary
        /// assets and are never judged here.
        /// </summary>
        string FindUnplayableImportReason(LocalGame localGame);
    }

    /// <summary>
    /// Peeks into an import unit and decides what to extract from it
    /// (<see cref="IGameArchiveExtractor"/> does the extracting). Narrow,
    /// game-focused archive handling for releases that wrap a single ROM
    /// in a .zip/.rar/.7z (a BlueRoms Switch release is a .7z around one .xci).
    /// Extracting on import is the only way those land as something a console
    /// library scanner can read.
    ///
    /// Two modes. Single-entry: exactly one ROM/disc image inside, extracted to
    /// a file. Whole-archive: no ROM entry at all, or a set of files that is one
    /// game (<see cref="GameFileSet"/>), which is the ordinary shape of a PC,
    /// PlayStation or Xbox release — the entire tree is unpacked into the game
    /// folder. The caller decides which is allowed, because the choice depends on
    /// the game's platform and this service never sees it.
    ///
    /// An archive may arrive as a multi-volume set (name.part01.rar, name.rar +
    /// name.r00, name.7z.001, name.zip.001, name.z01 + name.zip). The set is one
    /// import unit, keyed on its first volume, and is read through all its
    /// volumes; the gaps are found up front from the file names so an incomplete
    /// set is refused with the missing volume named instead of being half
    /// extracted.
    ///
    /// Deliberately separate from <c>NzbDrone.Common.IArchiveService</c>: that one
    /// is the updater/backup tool — ZIP + tar.gz only, and it runs a full-archive
    /// integrity test over every byte, which is fatal on a multi-gigabyte release.
    /// </summary>
    public class GameArchiveService : IGameArchiveService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IIgnoredExtensionService _ignoredExtensionService;
        private readonly Logger _logger;

        public GameArchiveService(IDiskProvider diskProvider, IIgnoredExtensionService ignoredExtensionService, Logger logger)
        {
            _diskProvider = diskProvider;
            _ignoredExtensionService = ignoredExtensionService;
            _logger = logger;
        }

        /// <summary>
        /// The most volume files of a set held open at once. Internal so a test can
        /// make a small set exceed it.
        /// </summary>
        internal int OpenVolumeLimit { get; set; } = VolumeHandlePool.DefaultOpenLimit;

        /// <summary>
        /// Peek at an import unit — a loose file <b>or</b> a release folder — and
        /// report the single game file inside it when the release is nothing but
        /// an archive wrapper. Returns null when the unit should be imported
        /// as-is, which is the overwhelmingly common case.
        ///
        /// Header-only: for .7z/.zip/.rar the central directory is parsed and
        /// uncompressed entry sizes read without decompressing any payload.
        /// </summary>
        public GameArchiveInspection InspectImportUnit(string path, bool allowWholeArchive = false)
        {
            if (path.IsNullOrWhiteSpace())
            {
                return null;
            }

            ArchiveVolumeSet unit;
            var isFolder = false;

            try
            {
                isFolder = _diskProvider.FolderExists(path);
                unit = isFolder ? FindArchiveUnitInFolder(path) : ResolveArchiveUnitForFile(path);
            }
            catch (GameArchiveExtractionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // A release that merely looks archive-shaped must never take the
                // whole import down; falling through leaves the status quo, and
                // NotArchiveSpecification rejects an uninspected archive.
                _logger.Debug(ex, "Unable to look for archives in {0}", path);

                return null;
            }

            if (unit == null)
            {
                return null;
            }

            try
            {
                return Inspect(unit, allowWholeArchive);
            }
            catch (GameArchiveExtractionException ex) when (isFolder && !unit.IsVolumeSet)
            {
                // A folder whose only archive cannot be read is left to the
                // plain folder transfer, as it always was: such an archive may be
                // an asset of an installed game, which must still import as it is.
                // A multi-volume set is never an asset, so those problems stand.
                _logger.Debug(ex, "Unable to inspect {0} for archive-wrapped game files", unit.FirstVolume);

                return null;
            }
        }

        public string FindUnplayableImportReason(LocalGame localGame)
        {
            var path = localGame?.Path;

            // An inspected archive is extracted on import, so what lands is the
            // game file inside it (or the PC tree), not the archive.
            if (path.IsNullOrWhiteSpace() || localGame.ArchiveInspection != null)
            {
                return null;
            }

            if (!_diskProvider.FolderExists(path))
            {
                return GameArchiveFiles.IsArchiveFile(path)
                    ? $"'{Path.GetFileName(path)}' is an archive that was not extracted, importing it would leave an unplayable archive in the game folder"
                    : null;
            }

            if (ArchiveImportRules.ArchivesAreGameContent(localGame.Game))
            {
                return null;
            }

            var archive = _diskProvider.GetFiles(path, true)
                .FirstOrDefault(f => GameArchiveFiles.IsArchiveFile(f) &&
                                     !DiskScanService.IsExcludedPath(path, f) &&
                                     !GameArchiveFiles.IsInReleaseExtraFolder(path, f) &&
                                     !_ignoredExtensionService.IsIgnored(f));

            return archive == null
                ? null
                : $"The release folder holds the archive '{Path.GetFileName(archive)}' which was not extracted, importing the folder would leave an unplayable archive in the game folder";
        }

        private ArchiveVolumeSet ResolveArchiveUnitForFile(string path)
        {
            if (!GameArchiveFiles.IsArchiveFile(path))
            {
                return null;
            }

            // An archive type the user ignores is never a game payload.
            if (_ignoredExtensionService.IsIgnored(path))
            {
                return null;
            }

            var directory = Path.GetDirectoryName(path);

            if (directory.IsNotNullOrWhiteSpace())
            {
                // Whichever volume we were handed, the import unit is the set.
                var set = ArchiveVolumes.Find(_diskProvider.GetFiles(directory, false))
                    .FirstOrDefault(s => s.ContainsFile(path));

                if (set != null)
                {
                    return _ignoredExtensionService.IsIgnored(set.FirstVolume) ? null : set;
                }
            }

            return GameArchiveFiles.IsContainer(path) ? ArchiveVolumeSet.ForSingle(path) : null;
        }

        /// <summary>
        /// The archive a release folder is wrapped around, or null when the
        /// folder is not that and must be transferred as it is: it holds
        /// something importable on its own, or no archive, or several archives
        /// and nothing says which is the game.
        /// </summary>
        private ArchiveVolumeSet FindArchiveUnitInFolder(string folder)
        {
            var files = _diskProvider.GetFiles(folder, true)
                .Where(f => !GameArchiveFiles.IsInReleaseExtraFolder(folder, f))
                .ToList();

            // A folder that is itself a dumped game or a disc set is not a wrapper:
            // an archive in it is one of its assets.
            if (GameFileSet.IsOneGame(files.Select(f => folder.GetRelativePath(f))))
            {
                return null;
            }

            // A volume is part of its archive, not a file of the release in its
            // own right, so the ignored list does not apply to volumes one by
            // one (a user who ignores r?? to keep fragments out of the library
            // must still get the set extracted). It applies to the set as a
            // whole, through its first volume.
            var sets = ArchiveVolumes.Find(files);
            var volumes = new HashSet<string>(sets.SelectMany(s => s.Volumes), StringComparer.OrdinalIgnoreCase);

            sets = sets.Where(s => !_ignoredExtensionService.IsIgnored(s.FirstVolume)).ToList();

            // Ignored files are not part of the release as far as the import is
            // concerned, so they can neither be the archive nor veto it.
            var others = files.Where(f => !volumes.Contains(f) && !_ignoredExtensionService.IsIgnored(f)).ToList();

            // Anything already importable on its own means the folder is not a
            // bare archive wrapper — leave it to the normal folder transfer.
            if (others.Any(f => !GameArchiveFiles.IsContainer(f) && MediaFileExtensions.IsGameFileExtension(Path.GetExtension(f))))
            {
                return null;
            }

            var singles = others.Where(GameArchiveFiles.IsContainer).ToList();
            var count = sets.Count + singles.Count;

            if (count == 1)
            {
                return sets.Count == 1 ? sets[0] : ArchiveVolumeSet.ForSingle(singles[0]);
            }

            if (count > 1 && sets.Any())
            {
                // A multi-volume archive must never be copied across as loose
                // fragments, and with several archives there is no telling which
                // one holds the game.
                var names = sets.Select(s => s.DisplayName).Concat(singles.Select(Path.GetFileName)).Take(4);

                throw new GameArchiveExtractionException(
                    $"Release holds {count} archives ({string.Join(", ", names)}) and Gamarr cannot tell which one is the game, extract it by hand or import the archives one at a time");
            }

            if (count > 1)
            {
                _logger.Debug("Found {0} archives in {1}, not treating it as an archive-wrapped release", count, folder);
            }

            return null;
        }

        private GameArchiveInspection Inspect(ArchiveVolumeSet unit, bool allowWholeArchive)
        {
            if (!unit.IsComplete)
            {
                throw new GameArchiveExtractionException(
                    $"Archive set '{unit.DisplayName}' is incomplete, missing {unit.DescribeMissingVolumes()}");
            }

            try
            {
                using (var opened = GameArchiveReader.Open(unit.Volumes, OpenVolumeLimit))
                {
                    var archive = opened.Archive;

                    if (!archive.IsComplete)
                    {
                        // The names ran without a gap but the data stops early:
                        // the last volume is missing or cut short.
                        throw new GameArchiveExtractionException(
                            $"{unit.Describe()} is incomplete, one or more of its volumes are missing or truncated");
                    }

                    var files = archive.Entries
                        .Where(e => !e.IsDirectory && e.Key.IsNotNullOrWhiteSpace())
                        .ToList();

                    if (files.Any(e => e.IsEncrypted))
                    {
                        throw new GameArchiveExtractionException($"{unit.Describe()} is password protected, Gamarr cannot extract it");
                    }

                    // Every entry counts, not only the one that would be extracted:
                    // a solid RAR reads through the entries it skips. One that records
                    // no size is taken when the volumes' headers show it can be read
                    // to the end of its data, and refused with the reason when not.
                    var layout = new Lazy<RarVolumeLayout>(() => RarVolumeWalker.Read(unit.Volumes));
                    var assessed = files.Select(e => new { Entry = e, Size = ArchiveEntrySize.Assess(archive, e, layout) }).ToList();
                    var refusal = assessed.Select(a => a.Size.Problem).FirstOrDefault(p => p != null);

                    if (refusal != null)
                    {
                        _logger.Debug("{0} cannot be extracted: {1}", unit.FirstVolume, refusal);

                        throw new GameArchiveExtractionException($"{unit.Describe()} {refusal}. {ArchiveFailure.CheckByHand}");
                    }

                    var sizeIsEstimate = assessed.Any(a => !a.Size.IsExact);

                    var candidates = files
                        .Where(e => GameArchiveFiles.ExtractableEntryExtensions.Contains(Path.GetExtension(e.Key)))
                        .ToList();

                    // A dumped game, a disc set or a package release is read whole
                    // whatever its files are called: a readme.md in it is not a
                    // Mega Drive ROM.
                    var isFileSet = allowWholeArchive &&
                                    (GameFileSet.IsOneGame(files.Select(e => e.Key)) || files.Any(e => ConsolePackages.IsPackage(e.Key)));

                    if (isFileSet || candidates.Count != 1)
                    {
                        // Zero ROM entries is the ordinary shape of a PC release or
                        // a console dump: executables, data files and subfolders,
                        // none of which can be collapsed into a single game file, so
                        // extract the whole tree. Several ROM entries in anything
                        // else stays refused — picking one would be a guess, and
                        // merging them is not a folder import.
                        if (allowWholeArchive && files.Count > 0 && (isFileSet || candidates.Count == 0))
                        {
                            // Whole-archive extraction copies the tree verbatim into
                            // the game folder with no further per-file checks
                            // (NotExecutableSpecification never sees the individual
                            // entries — the LocalGame it evaluates points at the
                            // archive, not at what's inside it). An archive wrapping
                            // nothing but Windows installers would otherwise land in
                            // the library unexamined, so refuse the whole-archive
                            // path for that shape and fall through to the "holds N
                            // extractable game files, expected exactly 1" refusal
                            // below — NotArchiveSpecification then rejects the
                            // uninspected archive outright.
                            if (ExecutablePayloads.IsInstallerOnlyPayload(files.Select(e => e.Key)))
                            {
                                _logger.Debug("{0} holds no single extractable game file and its entries are nothing but Windows installers; refusing whole-archive extraction", unit.FirstVolume);

                                return Refuse(unit, "holds nothing but Windows installers, which are never extracted into the library");
                            }

                            var totalSize = assessed.Sum(a => a.Size.Size);

                            _logger.Debug("{0} is not a single game file; extracting all {1} entries ({2} bytes uncompressed) as a game folder",
                                unit.FirstVolume,
                                files.Count,
                                totalSize);

                            var entrySizes = new Dictionary<string, long>();

                            foreach (var file in assessed.Where(a => !_ignoredExtensionService.IsIgnored(a.Entry.Key)))
                            {
                                entrySizes[file.Entry.Key] = file.Size.Size;
                            }

                            return new GameArchiveInspection
                            {
                                ArchivePath = unit.FirstVolume,
                                Volumes = unit.Volumes,
                                EntrySizes = entrySizes,
                                EntryName = null,
                                EntrySize = totalSize,
                                IsSizeEstimate = sizeIsEstimate,
                                ExtractWholeArchive = true,
                                EntryNames = files.Select(e => e.Key).ToList()
                            };
                        }

                        _logger.Debug("{0} holds {1} extractable game files, expected exactly 1", unit.FirstVolume, candidates.Count);

                        return Refuse(unit, candidates.Count == 0
                            ? "holds no game file that can be extracted for this platform"
                            : $"holds {candidates.Count} extractable game files, expected exactly 1");
                    }

                    var entry = candidates[0];
                    var entryAssessment = assessed.First(a => ReferenceEquals(a.Entry, entry)).Size;

                    _logger.Debug("{0} wraps a single game file: {1} ({2} bytes uncompressed{3})", unit.FirstVolume, entry.Key, entryAssessment.Size, entryAssessment.IsExact ? string.Empty : " at least");

                    return new GameArchiveInspection
                    {
                        ArchivePath = unit.FirstVolume,
                        Volumes = unit.Volumes,
                        EntryName = entry.Key,
                        EntrySize = entryAssessment.Size,
                        IsSizeEstimate = !entryAssessment.IsExact
                    };
                }
            }
            catch (GameArchiveExtractionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var reason = ArchiveFailure.Describe(ex);

                throw new GameArchiveExtractionException(reason != null
                    ? $"{unit.Describe()} {reason}"
                    : $"{unit.Describe()} could not be read: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// A single archive that does not fit is left alone (null), as it always
        /// was. A multi-volume set is refused with the reason: its volumes make
        /// no sense copied across one by one.
        /// </summary>
        private static GameArchiveInspection Refuse(ArchiveVolumeSet unit, string reason)
        {
            if (!unit.IsVolumeSet)
            {
                return null;
            }

            throw new GameArchiveExtractionException($"{unit.Describe()} {reason}");
        }
    }
}
