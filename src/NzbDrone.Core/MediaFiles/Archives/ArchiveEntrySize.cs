using System;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// The size to budget for an archive entry, told from headers alone, or why
    /// the entry cannot be extracted at all.
    /// </summary>
    internal sealed class ArchiveEntrySize
    {
        private ArchiveEntrySize()
        {
        }

        public long Size { get; private set; }

        /// <summary>
        /// The size is the size, not the least it can be.
        /// </summary>
        public bool IsExact { get; private set; }

        /// <summary>
        /// Why the entry cannot be extracted, to follow the archive's name; null when it can.
        /// </summary>
        public string Problem { get; private set; }

        public static ArchiveEntrySize Known(long size)
        {
            return new ArchiveEntrySize { Size = size, IsExact = true };
        }

        public static ArchiveEntrySize Estimate(long leastSize)
        {
            return new ArchiveEntrySize { Size = leastSize, IsExact = false };
        }

        public static ArchiveEntrySize Refused(string problem)
        {
            return new ArchiveEntrySize { Problem = problem, IsExact = true };
        }

        /// <summary>
        /// The size to budget for an entry, and whether it is the size or only the
        /// least it can be, or why the entry cannot be extracted at all.
        /// </summary>
        public static ArchiveEntrySize Assess(IArchive archive, IArchiveEntry entry, Lazy<RarVolumeLayout> layout)
        {
            if (!IsUnknown(entry))
            {
                return Known(entry.Size);
            }

            var what = $"does not record how large '{entry.Key}' is";

            if (archive.Type != ArchiveType.Rar)
            {
                return Refused($"{what}, which Gamarr's archive reader needs to extract it from a {archive.Type} archive");
            }

            var crc = GetRecordedCrc(entry);

            if (crc == null)
            {
                return Refused($"{what} or a CRC for it, so a complete extraction could not be told from a cut-off one");
            }

            var rar = layout.Value;

            if (rar.Problem != null)
            {
                return Refused($"{what}, and its volumes cannot be read to find out more: {rar.Problem}");
            }

            if (rar.IsRar5)
            {
                if (archive.IsSolid)
                {
                    return Refused($"{what}, and it is in a solid RAR 5 archive, where a file can only be decoded with the ones before it");
                }

                // Nothing but the packed data can be counted without decoding it.
                return Estimate(GetPackedSize(entry));
            }

            var file = FindFile(rar, crc.Value, GetPackedSize(entry));

            if (file == null)
            {
                return Refused($"{what}, and the headers of its volumes have no file with the CRC that it records, so Gamarr cannot tell what is in them");
            }

            if (!file.IsComplete)
            {
                return Refused($"{what}, and the volumes end before the file does");
            }

            if (file.IsStored)
            {
                // Stored: the packed data is the file, exactly.
                return Known(file.PackedSize);
            }

            if (file.UnpackVersion != 29 && file.UnpackVersion != 36)
            {
                return Refused($"{what}, and it is compressed for {DescribeUnpackVersion(file.UnpackVersion)}, which ends a file with no mark that tells where the data stops and so needs the size");
            }

            if (archive.IsSolid || file.IsSolid)
            {
                return Refused($"{what}, and it is in a solid archive, where a file can only be decoded with the ones before it and so needs the size of each");
            }

            return Estimate(file.PackedSize);
        }

        private static string DescribeUnpackVersion(int version)
        {
            switch (version)
            {
                case 15:
                    return "RAR 1.5";
                case 20:
                case 26:
                    return "RAR 2.x";
                default:
                    return $"RAR unpack version {version}";
            }
        }

        private static long GetPackedSize(IArchiveEntry entry)
        {
            try
            {
                return entry.CompressedSize;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>
        /// The file of the volumes' headers that an archive entry of no recorded
        /// size is. The CRC names the file; it is the one the archive records for
        /// it and the one the data is checked against. The packed size only tells
        /// two files that share it apart.
        /// </summary>
        private static RarFileLayout FindFile(RarVolumeLayout layout, long crc, long packedSize)
        {
            var matches = layout.Files.Where(f => f.SizeUnknown && f.Crc == crc).ToList();

            return matches.Count <= 1 ? matches.FirstOrDefault() : matches.FirstOrDefault(f => f.PackedSize == packedSize);
        }

        /// <summary>
        /// Whether the archive gives no usable uncompressed size for the entry.
        /// A RAR 1.5-4 file header whose size fields are all ones reads as -1,
        /// and the "size not known" markers of the other RAR headers read as
        /// long.MaxValue (SharpCompress 0.50.12, FileHeader). The RAR reader
        /// decodes by counting down from that size: -1 ends the decode before a
        /// single byte is produced, so the entry reads back empty and "fails its
        /// CRC check" (the reader's own, "file crc mismatch") in a fraction of a
        /// second whatever the data is like, and long.MaxValue decodes up to the
        /// end of the data and then stops with a size mismatch of its own (an
        /// <see cref="ArchiveOperationException"/>, see <see cref="CrcBoundedCopy"/>).
        /// Neither says anything about the volumes, so neither may be reported as
        /// damage, and a negative size must never be budgeted or recorded.
        /// </summary>
        public static bool IsUnknown(IArchiveEntry entry)
        {
            return RarVolumeWalker.IsUnknownSize(entry.Size);
        }

        /// <summary>
        /// The CRC-32 the archive stores for the entry, or null when there is
        /// none to check against (the format does not carry one for this entry,
        /// as with WinZip AES, which zeroes it).
        /// </summary>
        public static long? GetRecordedCrc(IArchiveEntry entry)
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
    }
}
