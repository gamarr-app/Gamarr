using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ICSharpCode.SharpZipLib.Checksum;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// Finds the stored (uncompressed) files of a RAR 1.5-4 multi-volume set whose
    /// header does not record how large they are, which is what some scene sets
    /// of one big ISO look like: the "large file" flag with an unpacked size of
    /// all ones. The RAR reader we use counts down from that size and so reads
    /// such a file back empty; 7-Zip simply reads the data to its end, which is
    /// what this does too.
    ///
    /// A stored file needs no decoder, only the block headers walked to find
    /// where its bytes are, so the format covered is small: the marker, the block
    /// headers (checked against their own CRC), and the file headers' sizes,
    /// flags, method and CRC. Anything else (compressed, encrypted, RAR 5,
    /// damaged headers, a chain of volumes that does not hang together) is not
    /// reported at all, and the caller refuses the set as it did before. The file
    /// CRC is not checked here: whoever reads the bytes back checks it, which is
    /// also what catches a volume that is missing from the middle (the names are
    /// checked for gaps before the volumes get here).
    /// </summary>
    public static class StoredRarReader
    {
        private const int BlockHeaderSize = 7;
        private const int FileHeaderSize = 32;
        private const int LargeFileHeaderSize = 40;
        private const int MaxTrackedEntries = 1024;

        private const byte ArchiveHeaderType = 0x73;
        private const byte FileHeaderType = 0x74;
        private const byte SubHeaderType = 0x7A;
        private const byte EndHeaderType = 0x7B;
        private const byte StoredMethod = 0x30;

        // Block flags.
        private const int HeadersEncryptedFlag = 0x0080;
        private const int LargeFlag = 0x0100;
        private const int HasDataFlag = 0x8000;

        // File header flags.
        private const int SplitBeforeFlag = 0x0001;
        private const int SplitAfterFlag = 0x0002;
        private const int EncryptedFlag = 0x0004;
        private const int DirectoryMask = 0x00E0;

        private static readonly byte[] Marker = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00 };

        /// <summary>
        /// The complete, stored files of the set that record no unpacked size,
        /// reading the volumes in the order given. Empty when there are none or
        /// the set is not something this can read.
        /// </summary>
        public static List<StoredRarEntry> ReadUnknownSizeEntries(IEnumerable<string> volumes)
        {
            var walk = new Walk();

            foreach (var volume in volumes)
            {
                if (!ReadVolume(volume, walk))
                {
                    return new List<StoredRarEntry>();
                }
            }

            return walk.Entries.Where(e => e.IsComplete && e.IsReadable).ToList();
        }

        private static bool ReadVolume(string volume, Walk walk)
        {
            using (var stream = new FileStream(volume, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var length = stream.Length;
                var marker = new byte[Marker.Length];

                if (length < Marker.Length || !ReadFully(stream, marker, 0, marker.Length) || !IsMarker(marker))
                {
                    return false;
                }

                var position = (long)Marker.Length;
                var start = new byte[BlockHeaderSize];

                while (position + BlockHeaderSize <= length)
                {
                    stream.Seek(position, SeekOrigin.Begin);

                    if (!ReadFully(stream, start, 0, start.Length))
                    {
                        return false;
                    }

                    var type = start[2];
                    var flags = BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(3));
                    var headerSize = BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(5));

                    if (headerSize < BlockHeaderSize || position + headerSize > length)
                    {
                        return false;
                    }

                    var header = new byte[headerSize];

                    Array.Copy(start, header, start.Length);

                    if (!ReadFully(stream, header, start.Length, headerSize - start.Length) || !HasValidCrc(header))
                    {
                        return false;
                    }

                    if (type == ArchiveHeaderType && (flags & HeadersEncryptedFlag) != 0)
                    {
                        return false;
                    }

                    if (!TryGetDataSize(header, type, flags, out var dataSize))
                    {
                        return false;
                    }

                    var dataStart = position + headerSize;

                    if (dataSize > length - dataStart)
                    {
                        // The volume stops before the data its header announces.
                        return false;
                    }

                    if (type == FileHeaderType && !ReadFileHeader(header, flags, volume, dataStart, dataSize, walk))
                    {
                        return false;
                    }

                    if (type == EndHeaderType)
                    {
                        break;
                    }

                    position = dataStart + dataSize;
                }

                return true;
            }
        }

        private static bool TryGetDataSize(byte[] header, byte type, int flags, out long dataSize)
        {
            dataSize = 0;

            if (type == FileHeaderType || type == SubHeaderType)
            {
                if (header.Length < FileHeaderSize)
                {
                    return false;
                }

                dataSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(7));

                if ((flags & LargeFlag) != 0)
                {
                    if (header.Length < LargeFileHeaderSize)
                    {
                        return false;
                    }

                    var high = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(FileHeaderSize));

                    if (high > int.MaxValue)
                    {
                        return false;
                    }

                    dataSize += (long)high << 32;
                }

                return true;
            }

            if ((flags & HasDataFlag) != 0)
            {
                if (header.Length < BlockHeaderSize + 4)
                {
                    return false;
                }

                dataSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(7));
            }

            return true;
        }

        private static bool ReadFileHeader(byte[] header, int flags, string volume, long dataStart, long dataSize, Walk walk)
        {
            // A directory holds no data and is no part of any file's chain.
            if ((flags & DirectoryMask) == DirectoryMask)
            {
                return true;
            }

            var splitBefore = (flags & SplitBeforeFlag) != 0;
            var splitAfter = (flags & SplitAfterFlag) != 0;
            var stored = header[25] == StoredMethod && (flags & EncryptedFlag) == 0;
            StoredRarEntry entry = null;

            if (splitBefore)
            {
                if (!walk.Continues)
                {
                    // Continues a file that no earlier volume started.
                    return false;
                }

                entry = walk.Continued;
            }
            else
            {
                if (walk.Continues)
                {
                    // The last volume's file went on in this one, and this is some other file.
                    return false;
                }

                // Only the files that do not record their size are of interest.
                if (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(11)) == uint.MaxValue)
                {
                    if (walk.Entries.Count >= MaxTrackedEntries)
                    {
                        return false;
                    }

                    entry = new StoredRarEntry();
                    walk.Entries.Add(entry);
                }
            }

            if (entry != null)
            {
                if (stored)
                {
                    entry.Parts.Add(new StoredRarEntry.Part { Volume = volume, Offset = dataStart, Length = dataSize });
                    entry.Size += dataSize;
                }
                else
                {
                    entry.IsReadable = false;
                }

                if (!splitAfter)
                {
                    // The last part carries the CRC of the whole file.
                    entry.Crc = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16));
                    entry.IsComplete = true;
                }
            }

            walk.Continues = splitAfter;
            walk.Continued = splitAfter ? entry : null;

            return true;
        }

        private static bool IsMarker(byte[] bytes)
        {
            for (var i = 0; i < Marker.Length; i++)
            {
                if (bytes[i] != Marker[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HasValidCrc(byte[] header)
        {
            var crc = new Crc32();

            crc.Update(new ArraySegment<byte>(header, 2, header.Length - 2));

            return (crc.Value & 0xFFFF) == BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(0));
        }

        private static bool ReadFully(Stream stream, byte[] buffer, int offset, int count)
        {
            var total = 0;

            while (total < count)
            {
                var read = stream.Read(buffer, offset + total, count - total);

                if (read <= 0)
                {
                    return false;
                }

                total += read;
            }

            return true;
        }

        private class Walk
        {
            public List<StoredRarEntry> Entries { get; } = new List<StoredRarEntry>();

            /// <summary>
            /// The file that went on at the end of the last volume read, when the
            /// last volume's last file did; null while it is one that is not tracked.
            /// </summary>
            public StoredRarEntry Continued { get; set; }

            public bool Continues { get; set; }
        }
    }
}
