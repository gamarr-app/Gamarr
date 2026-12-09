using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using ICSharpCode.SharpZipLib.Checksum;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// Walks the block headers of the volumes of a RAR 1.5-4 set and reports what
    /// they say about each file (<see cref="RarVolumeLayout"/>). Nothing is
    /// decoded and no data is read: each volume is read header by header, seeking
    /// over the data between them, so a set of hundreds of volumes costs a few
    /// reads per volume.
    ///
    /// The archive reader we use gets two things wrong that the headers can
    /// settle. A file of a set made from a pipe records no unpacked size (the size
    /// fields are all ones), which that reader takes for a size of -1 and so
    /// decodes to nothing, while 7-Zip and unrar read such a file to the end of its
    /// data. And a refusal needs a reason the reader cannot give: how the file is
    /// compressed, whether the volumes hold all of it.
    ///
    /// The headers are checked against their own CRC as the archive reader does,
    /// so what this cannot walk the reader would not have opened either; the
    /// difference is only that the reason is named here. RAR 5 volumes are not
    /// walked (<see cref="RarVolumeLayout.IsRar5"/>): their "size not known" flag
    /// reads as the largest size, which the reader decodes up to the end of the
    /// data without any help.
    /// </summary>
    internal static class RarVolumeWalker
    {
        /// <summary>
        /// A size from here up is not a size. A file header that records none has
        /// all ones in the size fields (or in the low half only, without the large
        /// file flag), which the reader takes for -1 or the largest number; no
        /// archive holds a file of nine exabytes.
        /// </summary>
        public const long UnknownSizeFloor = 0x7FFFFFFF00000000L;

        private const int BlockHeaderSize = 7;
        private const int FileHeaderSize = 32;
        private const int LargeFileHeaderSize = 40;
        private const int AddSizeOffset = 7;
        private const int UnpackedSizeOffset = 11;
        private const int CrcOffset = 16;
        private const int UnpackVersionOffset = 24;
        private const int MethodOffset = 25;
        private const int HighPackedSizeOffset = 32;
        private const int HighUnpackedSizeOffset = 36;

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
        private const int SolidFlag = 0x0010;
        private const int DirectoryMask = 0x00E0;

        private static readonly byte[] Marker = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00 };
        private static readonly byte[] Rar5Marker = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 };

        /// <summary>
        /// Whether a file's recorded size is "not known" in the way the reader
        /// cannot use: negative, or so large it can only be a marker.
        /// </summary>
        public static bool IsUnknownSize(long size)
        {
            return size < 0 || size >= UnknownSizeFloor;
        }

        /// <summary>
        /// Walks the volumes in the order given. Never throws for what is in them:
        /// a set that cannot be walked is reported through
        /// <see cref="RarVolumeLayout.Problem"/>, with whatever was found before
        /// the point where it failed.
        /// </summary>
        public static RarVolumeLayout Read(IEnumerable<string> volumes)
        {
            var layout = new RarVolumeLayout();
            var walk = new Walk();

            foreach (var volume in volumes)
            {
                var problem = ReadVolume(volume, layout, walk);

                if (problem != null)
                {
                    layout.Problem = problem;

                    return layout;
                }

                if (layout.IsRar5)
                {
                    return layout;
                }

                walk.Volumes++;
            }

            return layout;
        }

        private static string ReadVolume(string volume, RarVolumeLayout layout, Walk walk)
        {
            var name = Path.GetFileName(volume);

            using (var stream = new FileStream(volume, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var length = stream.Length;
                var marker = new byte[Rar5Marker.Length];
                var markerRead = ReadAvailable(stream, marker);

                if (markerRead >= Rar5Marker.Length && StartsWith(marker, Rar5Marker))
                {
                    if (walk.Volumes > 0)
                    {
                        return $"volume '{name}' is a RAR 5 volume in a set that starts as RAR 1.5-4";
                    }

                    layout.IsRar5 = true;

                    return null;
                }

                if (markerRead < Marker.Length || !StartsWith(marker, Marker))
                {
                    return $"volume '{name}' does not start with the RAR marker, it is not a RAR volume";
                }

                var position = (long)Marker.Length;
                var start = new byte[BlockHeaderSize];

                while (position + BlockHeaderSize <= length)
                {
                    stream.Seek(position, SeekOrigin.Begin);

                    if (!ReadFully(stream, start, 0, start.Length))
                    {
                        return $"volume '{name}' stops in the middle of the block header at byte {position}";
                    }

                    var type = start[2];
                    var flags = BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(3));
                    var headerSize = BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(5));

                    if (headerSize < BlockHeaderSize || position + headerSize > length)
                    {
                        return $"volume '{name}' has a block header at byte {position} that is {headerSize} bytes long, which does not fit the volume";
                    }

                    var header = new byte[headerSize];

                    Array.Copy(start, header, start.Length);

                    if (!ReadFully(stream, header, start.Length, headerSize - start.Length))
                    {
                        return $"volume '{name}' stops in the middle of the block header at byte {position}";
                    }

                    if (!HasValidCrc(header))
                    {
                        return $"volume '{name}' has a block header at byte {position} that fails its own CRC check";
                    }

                    if (type == ArchiveHeaderType && (flags & HeadersEncryptedFlag) != 0)
                    {
                        return $"volume '{name}' has encrypted headers";
                    }

                    if (!TryGetDataSize(header, type, flags, out var dataSize))
                    {
                        return $"volume '{name}' has a block header at byte {position} with sizes that make no sense";
                    }

                    var dataStart = position + headerSize;

                    if (dataSize > length - dataStart)
                    {
                        return $"volume '{name}' is truncated, it ends before the {dataSize} bytes of data that the block at byte {position} announces";
                    }

                    if (type == FileHeaderType)
                    {
                        var problem = ReadFileHeader(header, flags, volume, position, dataSize, layout, walk);

                        if (problem != null)
                        {
                            return problem;
                        }
                    }

                    if (type == EndHeaderType)
                    {
                        break;
                    }

                    position = dataStart + dataSize;
                }

                return null;
            }
        }

        private static string ReadFileHeader(byte[] header, int flags, string volume, long position, long dataSize, RarVolumeLayout layout, Walk walk)
        {
            // A directory holds no data and is no part of any file's chain.
            if ((flags & DirectoryMask) == DirectoryMask)
            {
                return null;
            }

            var name = Path.GetFileName(volume);
            var splitBefore = (flags & SplitBeforeFlag) != 0;
            var splitAfter = (flags & SplitAfterFlag) != 0;
            var encrypted = (flags & EncryptedFlag) != 0;
            RarFileLayout file;

            if (splitBefore)
            {
                if (walk.Open == null)
                {
                    return $"volume '{name}' continues a file that no earlier volume started";
                }

                file = walk.Open;
            }
            else
            {
                if (walk.Open != null)
                {
                    return $"volume '{name}' starts another file where the file of the volume before it should go on";
                }

                file = new RarFileLayout
                {
                    UnpackVersion = header[UnpackVersionOffset],
                    SizeUnknown = IsUnknownSize(GetUnpackedSize(header, flags))
                };

                layout.Files.Add(file);
            }

            file.PackedSize += dataSize;

            if (encrypted || header[MethodOffset] != StoredMethod)
            {
                file.IsStored = false;
            }

            if (encrypted)
            {
                file.IsEncrypted = true;
            }

            if ((flags & SolidFlag) != 0)
            {
                file.IsSolid = true;
            }

            // A negative size is what the reader takes for "nothing to decode".
            // Left as the largest size instead, it decodes up to the end of the data.
            if (GetUnpackedSize(header, flags) < 0)
            {
                AddPatch(layout, volume, CreateUnknownSizePatch(header, position));
            }

            if (!splitAfter)
            {
                // The last part carries the CRC of the whole file.
                file.Crc = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(CrcOffset));
                file.IsComplete = true;
            }

            walk.Open = splitAfter ? file : null;

            return null;
        }

        private static void AddPatch(RarVolumeLayout layout, string volume, RarHeaderPatch patch)
        {
            if (!layout.Patches.TryGetValue(volume, out var patches))
            {
                patches = new List<RarHeaderPatch>();
                layout.Patches.Add(volume, patches);
            }

            patches.Add(patch);
        }

        /// <summary>
        /// The file header with its unpacked size set to the largest size and its
        /// header CRC recomputed, which is all the reader needs to decode the file
        /// up to the end of its data. The rest of the header is as it was.
        /// </summary>
        private static RarHeaderPatch CreateUnknownSizePatch(byte[] header, long position)
        {
            var patched = new byte[header.Length];

            Array.Copy(header, patched, header.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(patched.AsSpan(UnpackedSizeOffset), uint.MaxValue);
            BinaryPrimitives.WriteUInt32LittleEndian(patched.AsSpan(HighUnpackedSizeOffset), 0x7FFFFFFFu);

            var crc = new Crc32();

            crc.Update(new ArraySegment<byte>(patched, 2, patched.Length - 2));
            BinaryPrimitives.WriteUInt16LittleEndian(patched.AsSpan(0), (ushort)(crc.Value & 0xFFFF));

            return new RarHeaderPatch { Offset = position, Bytes = patched };
        }

        /// <summary>
        /// The unpacked size as the archive reader reads it: all ones in the low
        /// half alone (no large file flag) is the largest size, and with the large
        /// file flag the two halves make one 64-bit number, a negative one when
        /// the high half has its top bit set.
        /// </summary>
        private static long GetUnpackedSize(byte[] header, int flags)
        {
            var low = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(UnpackedSizeOffset));

            if ((flags & LargeFlag) != 0)
            {
                var high = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(HighUnpackedSizeOffset));

                return unchecked((long)(((ulong)high << 32) | low));
            }

            return low == uint.MaxValue ? long.MaxValue : low;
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

                dataSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(AddSizeOffset));

                if ((flags & LargeFlag) != 0)
                {
                    if (header.Length < LargeFileHeaderSize)
                    {
                        return false;
                    }

                    var high = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(HighPackedSizeOffset));

                    // The packed size is always known; one with the top bit set is
                    // not a size.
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

                dataSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(AddSizeOffset));
            }

            return true;
        }

        private static bool StartsWith(byte[] bytes, byte[] prefix)
        {
            for (var i = 0; i < prefix.Length; i++)
            {
                if (bytes[i] != prefix[i])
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

        private static int ReadAvailable(Stream stream, byte[] buffer)
        {
            var total = 0;

            while (total < buffer.Length)
            {
                var read = stream.Read(buffer, total, buffer.Length - total);

                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total;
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
            /// <summary>
            /// Volumes walked so far.
            /// </summary>
            public int Volumes { get; set; }

            /// <summary>
            /// The file that went on at the end of the last volume read, null when
            /// the last file ended in it.
            /// </summary>
            public RarFileLayout Open { get; set; }
        }
    }
}
