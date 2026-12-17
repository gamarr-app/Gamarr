using System;
using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Test.Framework;
using SharpCompress.Common;

namespace NzbDrone.Core.Test.MediaFiles.Archives
{
    [TestFixture]
    public class CrcBoundedCopyFixture : CoreTest
    {
        private const int TailSize = 4096;

        private static byte[] RandomBytes(int count, int seed)
        {
            var bytes = new byte[count];

            new Random(seed).NextBytes(bytes);

            return bytes;
        }

        private static byte[] Concat(byte[] first, byte[] second)
        {
            var bytes = new byte[first.Length + second.Length];

            Array.Copy(first, bytes, first.Length);
            Array.Copy(second, 0, bytes, first.Length, second.Length);

            return bytes;
        }

        // CRC-32 as the archives record it, written out so the test checks the
        // code against the definition and not against itself.
        private static long Crc(byte[] data)
        {
            var state = 0xFFFFFFFFu;

            foreach (var b in data)
            {
                state ^= b;

                for (var bit = 0; bit < 8; bit++)
                {
                    state = (state & 1) != 0 ? (state >> 1) ^ 0xEDB88320u : state >> 1;
                }
            }

            return ~state;
        }

        [TestCase(100000, 0)]
        [TestCase(100000, 700)]
        [TestCase(1000, 300)]
        [TestCase(0, 50)]
        [TestCase(TailSize, 1)]
        [TestCase(TailSize + 1, 200)]
        public void should_copy_exactly_the_data_whatever_follows_it(int dataLength, int garbageLength)
        {
            var data = RandomBytes(dataLength, 1);
            var source = new MemoryStream(Concat(data, RandomBytes(garbageLength, 2)));
            var destination = new MemoryStream();

            var written = CrcBoundedCopy.Copy(source, destination, Crc(data), TailSize, null);

            written.Should().Be(dataLength);
            destination.ToArray().Should().Equal(data);
        }

        [Test]
        public void should_take_the_end_of_the_data_from_the_crc_when_the_reader_ends_with_its_own_error()
        {
            var data = RandomBytes(60000, 3);
            var source = new EndsWithError(data);
            var destination = new MemoryStream();

            var written = CrcBoundedCopy.Copy(source, destination, Crc(data), TailSize, null);

            written.Should().Be(data.Length);
            destination.ToArray().Should().Equal(data);
        }

        [Test]
        public void should_say_so_when_the_data_matches_its_crc_at_no_length()
        {
            var data = RandomBytes(60000, 4);
            var crc = Crc(data);

            data[30000] ^= 0xFF;

            CrcBoundedCopy.Copy(new MemoryStream(data), new MemoryStream(), crc, TailSize, null).Should().Be(-1);
        }

        [Test]
        public void should_say_so_when_the_data_ends_before_it_should()
        {
            var data = RandomBytes(60000, 5);
            var cut = new byte[50000];

            Array.Copy(data, cut, cut.Length);

            CrcBoundedCopy.Copy(new MemoryStream(cut), new MemoryStream(), Crc(data), TailSize, null).Should().Be(-1);
        }

        [Test]
        public void should_report_the_bytes_written_at_the_first_write_and_then_only_once_per_interval()
        {
            var data = RandomBytes(300000, 6);
            var reported = new List<long>();

            CrcBoundedCopy.Copy(new MemoryStream(data), new MemoryStream(), Crc(data), TailSize, reported.Add);

            reported.Should().HaveCount(1);
            reported[0].Should().BeGreaterThan(0);
        }

        [Test]
        public void should_stop_copying_when_the_checkpoint_says_so()
        {
            var data = RandomBytes(300000, 7);
            var destination = new MemoryStream();

            Assert.Throws<InvalidDataException>(() => CrcBoundedCopy.Copy(
                new MemoryStream(data),
                destination,
                Crc(data),
                TailSize,
                written => throw new InvalidDataException("disk is full")));

            destination.Length.Should().BeLessThan(data.Length);
        }

        // What the archive reader's stream does at the end of a file whose size it
        // was not told: hands over the data, then fails instead of returning zero.
        private sealed class EndsWithError : MemoryStream
        {
            public EndsWithError(byte[] data)
                : base(data)
            {
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                var read = base.Read(buffer, offset, count);

                if (read == 0)
                {
                    throw new ArchiveOperationException("unpacked file size does not match header");
                }

                return read;
            }
        }
    }
}
