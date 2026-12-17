using System;
using System.IO;
using ICSharpCode.SharpZipLib.Checksum;
using SharpCompress.Common;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// Copies a stream whose length is not known in advance, and lets the CRC the
    /// file is known to have say where it ends.
    ///
    /// The archive reader decodes a file of unrecorded size until its data runs
    /// out. It then either stops with an error of its own (it counted a size that
    /// was never going to be reached) or, for some compression methods, decodes a
    /// few more symbols out of the bytes that follow the data and hands those over
    /// as if they were part of the file. Neither says anything about the file
    /// itself, so the verdict is not taken from how the stream ends: the last
    /// bytes are held back instead, and once the stream is over the length at
    /// which the whole copy matches the CRC is the length of the file. A stream
    /// that matches at no length is damaged, whatever the reader made of it.
    /// </summary>
    internal static class CrcBoundedCopy
    {
        /// <summary>
        /// How much is held back. More than the few symbols the decoder can read
        /// past the end of the data, which come to some hundreds of bytes at most.
        /// </summary>
        public const int DefaultTailSize = 16384;

        /// <summary>
        /// How much is copied between two calls of the checkpoint.
        /// </summary>
        public const long CheckpointInterval = 64L * 1024 * 1024;

        private const int BufferSize = 81920;

        private static readonly uint[] Table = BuildTable();

        /// <summary>
        /// Copies <paramref name="source"/> to <paramref name="destination"/> up to
        /// the length at which it has the CRC <paramref name="expectedCrc"/>, and
        /// returns that length; -1 when it has that CRC at no length, in which case
        /// what was written to <paramref name="destination"/> is not the file and
        /// must be thrown away.
        /// <paramref name="checkpoint"/> is called with the number of bytes written so far at the first write and
        /// then every <see cref="CheckpointInterval"/> bytes, so that the caller can
        /// stop a copy that has no length to go by before it fills the disk.
        /// </summary>
        public static long Copy(Stream source, Stream destination, long expectedCrc, int tailSize, Action<long> checkpoint)
        {
            var crc = new Crc32();
            var held = new byte[tailSize + BufferSize];
            var heldCount = 0;
            var written = 0L;
            var nextCheckpoint = 0L;

            while (true)
            {
                var read = ReadChunk(source, held, heldCount, BufferSize);

                if (read == 0)
                {
                    break;
                }

                heldCount += read;

                if (heldCount > tailSize)
                {
                    var flush = heldCount - tailSize;

                    crc.Update(new ArraySegment<byte>(held, 0, flush));
                    destination.Write(held, 0, flush);
                    written += flush;
                    Buffer.BlockCopy(held, flush, held, 0, tailSize);
                    heldCount = tailSize;

                    if (checkpoint != null && written >= nextCheckpoint)
                    {
                        checkpoint(written);
                        nextCheckpoint = written + CheckpointInterval;
                    }
                }
            }

            var expected = (uint)expectedCrc;
            var state = ~(uint)crc.Value;
            var keep = ~state == expected ? 0 : -1;

            for (var i = 0; i < heldCount; i++)
            {
                state = Table[(state ^ held[i]) & 0xFF] ^ (state >> 8);

                if (~state == expected)
                {
                    keep = i + 1;
                }
            }

            if (keep < 0)
            {
                return -1;
            }

            destination.Write(held, 0, keep);

            return written + keep;
        }

        /// <summary>
        /// Reads from the archive reader's stream, which for a file of unrecorded
        /// size does not end with a zero but with an <see cref="ArchiveOperationException"/>
        /// ("unpacked file size does not match header") once the data is used up
        /// and the size it was counting down from is not. That is the end of the
        /// data and nothing else; the CRC decides what it was worth.
        /// </summary>
        private static int ReadChunk(Stream source, byte[] buffer, int offset, int count)
        {
            try
            {
                return source.Read(buffer, offset, count);
            }
            catch (ArchiveOperationException)
            {
                return 0;
            }
        }

        private static uint[] BuildTable()
        {
            var table = new uint[256];

            for (var i = 0u; i < 256; i++)
            {
                var value = i;

                for (var bit = 0; bit < 8; bit++)
                {
                    value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
                }

                table[i] = value;
            }

            return table;
        }
    }
}
