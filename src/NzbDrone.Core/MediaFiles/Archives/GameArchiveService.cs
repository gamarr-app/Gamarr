using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ICSharpCode.SharpZipLib.Checksum;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using SharpCompress.Archives;
using SharpCompress.Common;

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
        /// When true, an archive that holds no single extractable ROM entry is
        /// still reported — in whole-archive mode — instead of being refused.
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
        void ExtractEntry(GameArchiveInspection inspection, string destinationPath);
        void ExtractArchive(GameArchiveInspection inspection, string destinationFolder);
    }

    /// <summary>
    /// Narrow, game-focused archive handling for releases that wrap a single ROM
    /// in a .zip/.rar/.7z (a BlueRoms Switch release is a .7z around one .xci).
    /// Extracting on import is the only way those land as something a console
    /// library scanner can read.
    ///
    /// Two modes. Single-entry: exactly one ROM/disc image inside, extracted to
    /// a file. Whole-archive: no ROM entry at all, which is the ordinary shape of
    /// a PC release (exe, data files, subfolders) — the entire tree is unpacked
    /// into the game folder. The caller decides which is allowed, because the
    /// choice depends on the game's platform and this service never sees it.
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
        /// <summary>
        /// Container formats we will look inside. Deliberately short.
        /// </summary>
        public static readonly HashSet<string> ContainerExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            ".7z",
            ".rar",
            ".zip"
        };

        /// <summary>
        /// Entry formats worth extracting: console ROM/disc images that are a
        /// single self-contained file. PC payloads (.iso, .exe, .msi, .bin/.cue,
        /// repack .dat) are excluded on purpose — those archives hold a whole
        /// installer tree that must not be collapsed into one file.
        /// </summary>
        public static readonly HashSet<string> ExtractableEntryExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            // Nintendo Switch — the case this was built for; ownfoil only reads these three
            ".nsp",
            ".nsz",
            ".xci",

            // Nintendo Switch 2 package container (base + updates in one file)
            ".nup",

            // Handhelds / older Nintendo
            ".3ds",
            ".cia",
            ".dsi",
            ".fds",
            ".gb",
            ".gba",
            ".gbc",
            ".nds",
            ".nes",
            ".sfc",
            ".smc",

            // Nintendo 64 / GameCube / Wii
            ".ciso",
            ".gcz",
            ".n64",
            ".rvz",
            ".v64",
            ".wbfs",
            ".z64",

            // Sega / Atari / NEC / SNK / Bandai
            ".32x",
            ".a26",
            ".a52",
            ".a78",
            ".chd",
            ".gen",
            ".gg",
            ".lnx",
            ".md",
            ".ngc",
            ".ngp",
            ".pce",
            ".sg",
            ".sms",
            ".ws",
            ".wsc"
        };

        // Scene releases ship proof photos and sample clips in folders of these
        // names. They are not part of the game, so an archive inside one is not
        // a second archive.
        private static readonly Regex ReleaseExtraFolderRegex = new (@"(^|[\\/])(samples?|proofs?)([\\/]|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private readonly IDiskProvider _diskProvider;
        private readonly IIgnoredExtensionService _ignoredExtensionService;
        private readonly Logger _logger;

        public GameArchiveService(IDiskProvider diskProvider, IIgnoredExtensionService ignoredExtensionService, Logger logger)
        {
            _diskProvider = diskProvider;
            _ignoredExtensionService = ignoredExtensionService;
            _logger = logger;
        }

        public static bool IsContainer(string path)
        {
            return path.IsNotNullOrWhiteSpace() && ContainerExtensions.Contains(Path.GetExtension(path));
        }

        /// <summary>
        /// A container, or a volume of a multi-volume archive. Neither is ever a
        /// game file to be copied across as it is.
        /// </summary>
        public static bool IsArchiveFile(string path)
        {
            return IsContainer(path) || ArchiveVolumes.IsVolumeFileName(path);
        }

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

        /// <summary>
        /// Extract the one inspected entry to <paramref name="destinationPath"/>.
        /// Writes to a ".partial~" sibling and renames once complete, so a failed
        /// multi-gigabyte extract is never adopted as a game file by the next
        /// disk scan.
        /// </summary>
        public void ExtractEntry(GameArchiveInspection inspection, string destinationPath)
        {
            var partialPath = destinationPath + ".partial~";

            if (_diskProvider.FileExists(partialPath))
            {
                _logger.Debug("Removing stale partial extraction {0}", partialPath);
                _diskProvider.DeleteFile(partialPath);
            }

            _logger.Info("Extracting {0} from {1} to {2}", inspection.EntryName, inspection.ArchivePath, destinationPath);

            var volumes = inspection.GetVolumes();
            var stored = GetStoredEntries(volumes);

            try
            {
                EnsureVolumesExist(inspection, volumes);

                using (var archive = OpenArchive(volumes))
                {
                    var drain = MustReadSkippedEntries(archive);
                    IArchiveEntry entry = null;

                    foreach (var candidate in archive.Entries)
                    {
                        if (candidate.IsDirectory)
                        {
                            continue;
                        }

                        if (candidate.Key == inspection.EntryName)
                        {
                            entry = candidate;
                            break;
                        }

                        if (drain)
                        {
                            ReadAndDiscard(candidate);
                        }
                    }

                    if (entry == null)
                    {
                        throw new GameArchiveExtractionException($"Entry '{inspection.EntryName}' is no longer present in {GetSubject(inspection)}");
                    }

                    using (var outputStream = _diskProvider.OpenWriteStream(partialPath))
                    {
                        CopyEntry(entry, outputStream, GetSubject(inspection), stored);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_diskProvider.FileExists(partialPath))
                {
                    _diskProvider.DeleteFile(partialPath);
                }

                if (ex is GameArchiveExtractionException)
                {
                    throw;
                }

                var reason = DescribeFailure(ex);

                throw new GameArchiveExtractionException(reason != null
                    ? $"{GetSubject(inspection)} {reason}"
                    : $"Failed to extract '{inspection.EntryName}' from {GetSubject(inspection)}: {ex.Message}", ex);
            }

            _diskProvider.MoveFile(partialPath, destinationPath);
        }

        /// <summary>
        /// Extract every entry of a whole-archive inspection into
        /// <paramref name="destinationFolder"/> — the game folder. Writes the
        /// tree into a ".partial~" sibling first and only then promotes it, so a
        /// failed multi-gigabyte extract is never adopted as a game folder by the
        /// next disk scan.
        /// </summary>
        public void ExtractArchive(GameArchiveInspection inspection, string destinationFolder)
        {
            var partialPath = destinationFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".partial~";

            if (_diskProvider.FolderExists(partialPath))
            {
                _logger.Debug("Removing stale partial extraction folder {0}", partialPath);
                _diskProvider.DeleteFolder(partialPath, true);
            }

            _logger.Info("Extracting all of {0} to {1}", inspection.ArchivePath, destinationFolder);

            var volumes = inspection.GetVolumes();
            var stored = GetStoredEntries(volumes);
            var extracted = 0;

            try
            {
                EnsureVolumesExist(inspection, volumes);

                _diskProvider.CreateFolder(partialPath);

                using (var archive = OpenArchive(volumes))
                {
                    var drain = MustReadSkippedEntries(archive);

                    foreach (var entry in archive.Entries)
                    {
                        if (entry.IsDirectory || entry.Key.IsNullOrWhiteSpace())
                        {
                            continue;
                        }

                        if (_ignoredExtensionService.IsIgnored(entry.Key))
                        {
                            _logger.Debug("Skipping ignored archive entry '{0}' in {1}", entry.Key, inspection.ArchivePath);

                            if (drain)
                            {
                                ReadAndDiscard(entry);
                            }

                            continue;
                        }

                        var relativePath = GetSafeRelativePath(entry.Key);

                        if (relativePath == null)
                        {
                            // An entry key can carry "..", a leading "/" or a
                            // drive letter; writing it verbatim would land
                            // outside the game folder.
                            _logger.Warn("Skipping unsafe archive entry '{0}' in {1}", entry.Key, inspection.ArchivePath);

                            if (drain)
                            {
                                ReadAndDiscard(entry);
                            }

                            continue;
                        }

                        var targetPath = Path.Combine(partialPath, relativePath);
                        var targetFolder = Path.GetDirectoryName(targetPath);

                        if (targetFolder.IsNotNullOrWhiteSpace() && !_diskProvider.FolderExists(targetFolder))
                        {
                            _diskProvider.CreateFolder(targetFolder);
                        }

                        using (var outputStream = _diskProvider.OpenWriteStream(targetPath))
                        {
                            CopyEntry(entry, outputStream, GetSubject(inspection), stored);
                        }

                        extracted++;
                    }
                }

                if (extracted == 0)
                {
                    throw new GameArchiveExtractionException($"No extractable entries remain in {GetSubject(inspection)}");
                }

                PromotePartialFolder(partialPath, destinationFolder);
            }
            catch (Exception ex)
            {
                CleanUpPartialFolder(partialPath);

                if (ex is GameArchiveExtractionException)
                {
                    throw;
                }

                var reason = DescribeFailure(ex);

                throw new GameArchiveExtractionException(reason != null
                    ? $"{GetSubject(inspection)} {reason}"
                    : $"Failed to extract {GetSubject(inspection)} to {destinationFolder}: {ex.Message}", ex);
            }

            _logger.Debug("Extracted {0} entries from {1} into {2}", extracted, inspection.ArchivePath, destinationFolder);
        }

        /// <summary>
        /// Move the completed partial tree into place. The game folder normally
        /// already exists (the mover created it), so the contents are moved in
        /// one level down rather than renaming the directory itself.
        /// </summary>
        private void PromotePartialFolder(string partialPath, string destinationFolder)
        {
            if (!_diskProvider.FolderExists(destinationFolder))
            {
                _diskProvider.MoveFolder(partialPath, destinationFolder);

                return;
            }

            foreach (var folder in _diskProvider.GetDirectories(partialPath).ToList())
            {
                var name = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

                _diskProvider.MoveFolder(folder, Path.Combine(destinationFolder, name));
            }

            foreach (var file in _diskProvider.GetFiles(partialPath, false).ToList())
            {
                _diskProvider.MoveFile(file, Path.Combine(destinationFolder, Path.GetFileName(file)), true);
            }

            _diskProvider.DeleteFolder(partialPath, true);
        }

        private void CleanUpPartialFolder(string partialPath)
        {
            try
            {
                if (_diskProvider.FolderExists(partialPath))
                {
                    _diskProvider.DeleteFolder(partialPath, true);
                }
            }
            catch (Exception ex)
            {
                // Never mask the extraction failure with a cleanup failure.
                _logger.Warn(ex, "Unable to clean up partial extraction folder {0}", partialPath);
            }
        }

        /// <summary>
        /// Normalise an archive entry key to a path that cannot escape the
        /// destination, or null when it is not safe to write at all.
        /// </summary>
        private static string GetSafeRelativePath(string entryKey)
        {
            var normalized = entryKey.Replace('\\', '/').Trim();

            if (normalized.IsNullOrWhiteSpace() || normalized.StartsWith("/") || normalized.StartsWith("~/"))
            {
                return null;
            }

            var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (segments.Length == 0)
            {
                return null;
            }

            foreach (var segment in segments)
            {
                // ".." escapes, "." is a no-op segment, and a colon is either a
                // drive letter or an NTFS alternate data stream.
                if (segment == "." || segment == ".." || segment.Contains(':'))
                {
                    return null;
                }
            }

            return Path.Combine(segments);
        }

        /// <summary>
        /// The archive reader for the given files. More than one file means a
        /// multi-volume set, which the reader takes in the order given; the
        /// names were already checked for gaps, so it is handed exactly the
        /// volumes that exist instead of searching for them itself.
        /// </summary>
        private static IArchive OpenArchive(IEnumerable<string> volumes)
        {
            return ArchiveFactory.Open(volumes.Select(v => new FileInfo(v)).ToList());
        }

        /// <summary>
        /// A solid RAR keeps its decoder state from one entry to the next, so an
        /// entry that is left unread corrupts every entry after it. Entries we
        /// do not want must still be read through.
        /// </summary>
        private static bool MustReadSkippedEntries(IArchive archive)
        {
            return archive.Type == ArchiveType.Rar && archive.IsSolid;
        }

        /// <summary>
        /// Write one entry out and check it against the CRC the archive records
        /// for it. The archive reader does not do this for every format (RAR
        /// entries opened through the archive API are not checked at all), and a
        /// bad volume decodes to plausible garbage: without the check a damaged
        /// download would be imported as a game that does not run.
        /// </summary>
        private static void CopyEntry(IArchiveEntry entry, Stream destination, string subject, Lazy<List<StoredRarEntry>> stored)
        {
            if (HasUnknownSize(entry))
            {
                // The archive reader would hand back an empty stream for this
                // and fail the CRC below, blaming the data. A stored file needs
                // no decoder, so it is read straight from the volumes instead,
                // and checked against the CRC all the same.
                var storedEntry = FindStoredEntry(entry, stored);

                if (storedEntry == null)
                {
                    throw new GameArchiveExtractionException(DescribeUnknownSize(subject, entry.Key));
                }

                using (var source = storedEntry.Open())
                {
                    CopyAndCheck(source, destination, storedEntry.Crc, entry.Key, subject);
                }

                return;
            }

            var expected = GetRecordedCrc(entry);

            using (var source = entry.OpenEntryStream())
            {
                if (expected == null)
                {
                    source.CopyTo(destination);

                    return;
                }

                CopyAndCheck(source, destination, expected.Value, entry.Key, subject);
            }
        }

        private static void CopyAndCheck(Stream source, Stream destination, long expectedCrc, string entryKey, string subject)
        {
            var crc = new Crc32();
            var buffer = new byte[81920];
            int read;

            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                crc.Update(new ArraySegment<byte>(buffer, 0, read));
                destination.Write(buffer, 0, read);
            }

            if (crc.Value != expectedCrc)
            {
                throw new GameArchiveExtractionException($"{subject} failed its CRC check on '{entryKey}', the archive data is damaged");
            }
        }

        /// <summary>
        /// The CRC-32 the archive stores for the entry, or null when there is
        /// none to check against (the format does not carry one for this entry,
        /// as with WinZip AES, which zeroes it).
        /// </summary>
        private static long? GetRecordedCrc(IArchiveEntry entry)
        {
            try
            {
                var crc = entry.Crc;

                return crc == 0 && entry.Size > 0 ? null : crc;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Whether the archive gives no usable uncompressed size for the entry.
        /// A RAR 1.5-4 file header whose size fields are all ones reads as -1,
        /// and the "size not known" markers of the other RAR headers read as
        /// long.MaxValue (SharpCompress 1.0.0, FileHeader). The RAR reader
        /// decodes by counting down from that size: -1 ends the decode before a
        /// single byte is produced, so the entry reads back empty and "fails its
        /// CRC check" in a fraction of a second whatever the data is like, and
        /// long.MaxValue ends in a size mismatch once the real data runs out.
        /// Neither says anything about the volumes, so neither may be reported
        /// as damage, and a negative size must never be budgeted or recorded.
        /// </summary>
        private static bool HasUnknownSize(IArchiveEntry entry)
        {
            var size = entry.Size;

            return size < 0 || size == long.MaxValue;
        }

        /// <summary>
        /// The volumes' own account of an entry that records no size, when it is a
        /// stored file of a RAR 1.5-4 set (<see cref="StoredRarReader"/>), which is
        /// then as large as the data its volumes hold. Null for anything else. The
        /// volumes are read once, and only when there is such an entry.
        /// </summary>
        private static StoredRarEntry FindStoredEntry(IArchiveEntry entry, Lazy<List<StoredRarEntry>> stored)
        {
            long crc;
            long packedSize;

            try
            {
                crc = entry.Crc;
                packedSize = entry.CompressedSize;
            }
            catch (Exception)
            {
                return null;
            }

            // The CRC names the file; it is the one the archive records for it and
            // the one the data is checked against, so a stored file that carries it
            // is this one. The packed size only tells two of them apart.
            var matches = stored.Value.Where(e => e.Crc == crc).ToList();

            return matches.Count <= 1 ? matches.FirstOrDefault() : matches.FirstOrDefault(e => e.Size == packedSize);
        }

        private static Lazy<List<StoredRarEntry>> GetStoredEntries(List<string> volumes)
        {
            return new Lazy<List<StoredRarEntry>>(() => StoredRarReader.ReadUnknownSizeEntries(volumes));
        }

        private static long GetSize(IArchiveEntry entry, Lazy<List<StoredRarEntry>> stored)
        {
            if (!HasUnknownSize(entry))
            {
                return entry.Size;
            }

            var storedEntry = FindStoredEntry(entry, stored);

            return storedEntry != null ? storedEntry.Size : entry.Size;
        }

        private static string DescribeUnknownSize(string subject, string entryKey)
        {
            return $"{subject} does not record how large '{entryKey}' is. Gamarr's archive reader needs that to extract it, except for a file stored uncompressed in a plain RAR 1.5-4 set, which this is not or cannot be read as, so it cannot be imported. " +
                   "The data is not necessarily damaged: check the set with 7-Zip or unrar and extract it by hand";
        }

        private static void ReadAndDiscard(IArchiveEntry entry)
        {
            // Such an entry reads back empty, and a file that is stored leaves no
            // decoder state behind for the entries after it to depend on.
            if (HasUnknownSize(entry))
            {
                return;
            }

            using (var stream = entry.OpenEntryStream())
            {
                stream.CopyTo(Stream.Null);
            }
        }

        private void EnsureVolumesExist(GameArchiveInspection inspection, List<string> volumes)
        {
            // The peek and the extraction can be hours apart (the release waits
            // for the queue), and a download client may clean up in between.
            var gone = volumes.Where(v => !_diskProvider.FileExists(v)).ToList();

            if (gone.Any())
            {
                throw new GameArchiveExtractionException(
                    $"{GetSubject(inspection)} is missing volume {string.Join(", ", gone.Select(Path.GetFileName))}, it was removed after the release was checked");
            }
        }

        private static string GetSubject(GameArchiveInspection inspection)
        {
            return ArchiveVolumeSet.Describe(inspection.ArchivePath, inspection.GetVolumes().Count);
        }

        /// <summary>
        /// A user-facing reason for a failure the archive reader reports, phrased
        /// to follow the archive's name ("Archive 'x.rar' is password protected"),
        /// or null when it is not one we can put a name to.
        /// </summary>
        private static string DescribeFailure(Exception ex)
        {
            if (ex is SharpCompress.Common.CryptographicException)
            {
                return "is password protected, Gamarr cannot extract it";
            }

            if (ex is IncompleteArchiveException || ex is MultiVolumeExtractionException)
            {
                return "is incomplete, one or more of its volumes are missing or truncated";
            }

            if (ex is EndOfStreamException)
            {
                return "ended unexpectedly, one of its volumes is probably truncated";
            }

            if (ex is InvalidFormatException || ex is InvalidDataException)
            {
                return ex.Message.Contains("crc", StringComparison.OrdinalIgnoreCase)
                    ? "failed its CRC check, the archive data is damaged"
                    : $"is damaged or is not a valid archive ({ex.Message})";
            }

            if (ex is InvalidOperationException && ex.Message.Contains("Cannot determine compressed stream type", StringComparison.OrdinalIgnoreCase))
            {
                return "is not a valid archive";
            }

            return null;
        }

        private ArchiveVolumeSet ResolveArchiveUnitForFile(string path)
        {
            if (!IsArchiveFile(path))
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

            return IsContainer(path) ? ArchiveVolumeSet.ForSingle(path) : null;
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
                .Where(f => !IsInReleaseExtraFolder(folder, f))
                .ToList();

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
            if (others.Any(f => !IsContainer(f) && MediaFileExtensions.IsGameFileExtension(Path.GetExtension(f))))
            {
                return null;
            }

            var singles = others.Where(IsContainer).ToList();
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

        private static bool IsInReleaseExtraFolder(string folder, string file)
        {
            var root = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var directory = Path.GetDirectoryName(file);

            if (directory == null || directory.Length <= root.Length || !directory.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return ReleaseExtraFolderRegex.IsMatch(directory.AsSpan(root.Length));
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
                using (var archive = OpenArchive(unit.Volumes))
                {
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
                    // no size is only taken when it is a stored file the volumes can
                    // vouch for the size of.
                    var stored = GetStoredEntries(unit.Volumes);
                    var unknownSize = files.FirstOrDefault(e => HasUnknownSize(e) && FindStoredEntry(e, stored) == null);

                    if (unknownSize != null)
                    {
                        _logger.Debug("{0} records size {1} for '{2}', which cannot be extracted", unit.FirstVolume, unknownSize.Size, unknownSize.Key);

                        throw new GameArchiveExtractionException(DescribeUnknownSize(unit.Describe(), unknownSize.Key));
                    }

                    var candidates = files
                        .Where(e => ExtractableEntryExtensions.Contains(Path.GetExtension(e.Key)))
                        .ToList();

                    if (candidates.Count != 1)
                    {
                        // Zero ROM entries is the ordinary shape of a PC release: an
                        // exe, data files and subfolders, none of which can be
                        // collapsed into a single game file. Those games import at
                        // folder granularity anyway, so extract the whole tree.
                        // Several ROM entries stays refused — picking one would be a
                        // guess, and merging them is not a folder import.
                        if (candidates.Count == 0 && allowWholeArchive && files.Count > 0)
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
                            if (FileExtensions.IsInstallerOnlyPayload(files.Select(e => e.Key)))
                            {
                                _logger.Debug("{0} holds no single extractable game file and its entries are nothing but Windows installers; refusing whole-archive extraction", unit.FirstVolume);

                                return Refuse(unit, "holds nothing but Windows installers, which are never extracted into the library");
                            }

                            var totalSize = files.Sum(e => GetSize(e, stored));

                            _logger.Debug("{0} holds no single extractable game file; extracting all {1} entries ({2} bytes uncompressed) as a game folder",
                                unit.FirstVolume,
                                files.Count,
                                totalSize);

                            return new GameArchiveInspection
                            {
                                ArchivePath = unit.FirstVolume,
                                Volumes = unit.Volumes,
                                EntryName = null,
                                EntrySize = totalSize,
                                ExtractWholeArchive = true
                            };
                        }

                        _logger.Debug("{0} holds {1} extractable game files, expected exactly 1", unit.FirstVolume, candidates.Count);

                        return Refuse(unit, candidates.Count == 0
                            ? "holds no game file that can be extracted for this platform"
                            : $"holds {candidates.Count} extractable game files, expected exactly 1");
                    }

                    var entry = candidates[0];
                    var entrySize = GetSize(entry, stored);

                    _logger.Debug("{0} wraps a single game file: {1} ({2} bytes uncompressed)", unit.FirstVolume, entry.Key, entrySize);

                    return new GameArchiveInspection
                    {
                        ArchivePath = unit.FirstVolume,
                        Volumes = unit.Volumes,
                        EntryName = entry.Key,
                        EntrySize = entrySize
                    };
                }
            }
            catch (GameArchiveExtractionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var reason = DescribeFailure(ex);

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
