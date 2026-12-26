using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ICSharpCode.SharpZipLib.Checksum;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using SharpCompress.Archives;

namespace NzbDrone.Core.MediaFiles.Archives
{
    public interface IGameArchiveExtractor
    {
        void ExtractEntry(GameArchiveInspection inspection, string destinationPath);
        void ExtractArchive(GameArchiveInspection inspection, string destinationFolder);
    }

    /// <summary>
    /// Extracts what <see cref="IGameArchiveService"/> found, once the import
    /// has been approved.
    /// </summary>
    public class GameArchiveExtractor : IGameArchiveExtractor
    {
        // What an extraction of a file with no recorded size leaves free on the
        // disk at least, whatever the import's own reserve is set to.
        private const long MinimumReserve = 256L * 1024 * 1024;

        private readonly IDiskProvider _diskProvider;
        private readonly IIgnoredExtensionService _ignoredExtensionService;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public GameArchiveExtractor(IDiskProvider diskProvider, IIgnoredExtensionService ignoredExtensionService, IConfigService configService, Logger logger)
        {
            _diskProvider = diskProvider;
            _ignoredExtensionService = ignoredExtensionService;
            _configService = configService;
            _logger = logger;
        }

        /// <summary>
        /// The most volume files of a set held open at once. Internal so a test can
        /// make a small set exceed it.
        /// </summary>
        internal int OpenVolumeLimit { get; set; } = VolumeHandlePool.DefaultOpenLimit;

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
            var extractedSize = 0L;

            try
            {
                EnsureVolumesExist(inspection, volumes);

                using (var opened = GameArchiveReader.OpenForExtraction(volumes, GetSubject(inspection), OpenVolumeLimit))
                {
                    var archive = opened.Archive;
                    var drain = GameArchiveReader.MustReadSkippedEntries(archive);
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
                            GameArchiveReader.ReadAndDiscard(candidate);
                        }
                    }

                    if (entry == null)
                    {
                        throw new GameArchiveExtractionException($"Entry '{inspection.EntryName}' is no longer present in {GetSubject(inspection)}");
                    }

                    using (var outputStream = _diskProvider.OpenWriteStream(partialPath))
                    {
                        extractedSize = CopyEntry(entry, outputStream, GetSubject(inspection), partialPath);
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

                var reason = ArchiveFailure.Describe(ex);

                throw new GameArchiveExtractionException(reason != null
                    ? $"{GetSubject(inspection)} {reason}"
                    : $"Failed to extract '{inspection.EntryName}' from {GetSubject(inspection)}: {ex.Message}", ex);
            }

            _diskProvider.MoveFile(partialPath, destinationPath);
            inspection.ExtractedSize = extractedSize;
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
            var extracted = 0;
            var extractedSize = 0L;

            try
            {
                EnsureVolumesExist(inspection, volumes);

                _diskProvider.CreateFolder(partialPath);

                using (var opened = GameArchiveReader.OpenForExtraction(volumes, GetSubject(inspection), OpenVolumeLimit))
                {
                    var archive = opened.Archive;
                    var drain = GameArchiveReader.MustReadSkippedEntries(archive);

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
                                GameArchiveReader.ReadAndDiscard(entry);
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
                                GameArchiveReader.ReadAndDiscard(entry);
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
                            extractedSize += CopyEntry(entry, outputStream, GetSubject(inspection), targetPath);
                        }

                        extracted++;
                    }
                }

                if (extracted == 0)
                {
                    throw new GameArchiveExtractionException($"No extractable entries remain in {GetSubject(inspection)}");
                }

                PromotePartialFolder(partialPath, destinationFolder);

                inspection.ExtractedSize = extractedSize;
            }
            catch (Exception ex)
            {
                CleanUpPartialFolder(partialPath);

                if (ex is GameArchiveExtractionException)
                {
                    throw;
                }

                var reason = ArchiveFailure.Describe(ex);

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
        /// Write one entry out and check it against the CRC the archive records
        /// for it. The archive reader does not do this for every format (a 7z
        /// entry opened through the archive API is not checked at all, a RAR one
        /// only when it is read to its end and not when it is encrypted), and a
        /// bad volume decodes to plausible garbage: without the check a damaged
        /// download would be imported as a game that does not run.
        /// </summary>
        /// <returns>The number of bytes written.</returns>
        private long CopyEntry(IArchiveEntry entry, Stream destination, string subject, string outputPath)
        {
            if (ArchiveEntrySize.IsUnknown(entry))
            {
                return CopyUnknownSize(entry, destination, subject, outputPath);
            }

            var expected = ArchiveEntrySize.GetRecordedCrc(entry);

            using (var source = entry.OpenEntryStream())
            {
                return CopyAndCheck(source, destination, expected, entry.Key, subject);
            }
        }

        /// <summary>
        /// Write out an entry whose header records no size. The archive reader
        /// decodes it up to the end of its data (the volumes were given it with
        /// the largest size, see <see cref="GameArchiveReader.OpenForExtraction"/>), and the CRC the
        /// archive records for the file settles where the file ends and whether it
        /// is whole (<see cref="CrcBoundedCopy"/>): a file that matches its CRC is
        /// the file, whatever the reader made of the end of its data, and a
        /// damaged one fails the check like any other. With no size to budget
        /// for, the disk is watched while it is written.
        /// </summary>
        private long CopyUnknownSize(IArchiveEntry entry, Stream destination, string subject, string outputPath)
        {
            var expected = ArchiveEntrySize.GetRecordedCrc(entry);

            if (expected == null)
            {
                throw new GameArchiveExtractionException($"{subject} records neither a size nor a CRC for '{entry.Key}', so a complete extraction could not be told from a cut-off one. {ArchiveFailure.CheckByHand}");
            }

            var folder = Path.GetDirectoryName(outputPath);

            using (var source = entry.OpenEntryStream())
            {
                var written = CrcBoundedCopy.Copy(source, destination, expected.Value, CrcBoundedCopy.DefaultTailSize, size => EnsureRoomToContinue(folder, size, subject, entry.Key));

                if (written < 0)
                {
                    throw new GameArchiveExtractionException($"{subject} failed its CRC check on '{entry.Key}': the archive records no size for it, so it was read to the end of its data, and that does not match the CRC the archive records. The data may be damaged. {ArchiveFailure.CheckByHand}");
                }

                return written;
            }
        }

        /// <summary>
        /// An entry of unrecorded size is not budgeted for when the release is
        /// checked, so the disk is checked as it is written, and the extraction
        /// stops before the disk is full instead of after.
        /// </summary>
        private void EnsureRoomToContinue(string folder, long written, string subject, string entryKey)
        {
            if (_configService.SkipFreeSpaceCheckWhenImporting)
            {
                return;
            }

            var free = _diskProvider.GetAvailableSpace(folder);

            if (!free.HasValue)
            {
                return;
            }

            var reserve = Math.Max(_configService.MinimumFreeSpaceWhenImporting.Megabytes(), MinimumReserve);

            if (free.Value < reserve)
            {
                throw new GameArchiveExtractionException(
                    $"{subject} records no size for '{entryKey}' and has used {written} bytes extracting it, which leaves {free.Value} bytes free on the disk, below the {reserve} bytes kept in reserve. Extraction was stopped before the disk fills up, free up space and import it again");
            }
        }

        /// <summary>
        /// Copies an entry and checks it against <paramref name="expectedCrc"/>, which
        /// is null when the archive has none for the entry.
        /// </summary>
        private static long CopyAndCheck(Stream source, Stream destination, long? expectedCrc, string entryKey, string subject)
        {
            var crc = new Crc32();
            var buffer = new byte[81920];
            var total = 0L;
            int read;

            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                crc.Update(new ArraySegment<byte>(buffer, 0, read));
                destination.Write(buffer, 0, read);
                total += read;
            }

            if (expectedCrc.HasValue && crc.Value != expectedCrc.Value)
            {
                throw new GameArchiveExtractionException($"{subject} failed its CRC check on '{entryKey}', the archive data is damaged");
            }

            return total;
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
    }
}
