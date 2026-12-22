using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.Archives
{
    [TestFixture]
    public class PooledVolumeStreamFixture : CoreTest
    {
        private const int VolumeSize = 100;

        // Far more volumes than any pool limit, and than the 1024 descriptors a
        // container commonly gets for a process once the rest of Gamarr holds its own.
        private const int ManyVolumes = 600;

        private string[] GivenVolumes(int count)
        {
            var folder = Path.Combine(TempFolder, "Volumes");

            Directory.CreateDirectory(folder);

            return Enumerable.Range(0, count)
                             .Select(i =>
                             {
                                 var path = Path.Combine(folder, $"release.r{i:D3}");

                                 File.WriteAllBytes(path, Content(i));

                                 return path;
                             })
                             .ToArray();
        }

        private static byte[] Content(int volume)
        {
            return Enumerable.Range(0, VolumeSize).Select(j => (byte)((volume * 7) + j)).ToArray();
        }

        private static byte[] ReadAll(Stream stream)
        {
            var bytes = new byte[VolumeSize];
            var read = 0;

            while (read < bytes.Length)
            {
                var count = stream.Read(bytes, read, bytes.Length - read);

                if (count == 0)
                {
                    break;
                }

                read += count;
            }

            return bytes.Take(read).ToArray();
        }

        private static void ShouldBeHeldByNobody(IEnumerable<string> files)
        {
            // A file opened with FileShare.None is refused while any other handle
            // on it is open, on Windows and, through the file lock .NET takes, on
            // Linux and macOS too.
            foreach (var file in files)
            {
                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                }
            }
        }

        [Test]
        public void should_not_open_a_file_for_anything_but_a_read()
        {
            var files = GivenVolumes(10);
            var pool = new VolumeHandlePool(4);
            var streams = ArchiveVolumeStreams.Open(files, null, pool);

            foreach (var stream in streams)
            {
                stream.Length.Should().Be(VolumeSize);
                stream.Position = 5;
                stream.Seek(-10, SeekOrigin.End).Should().Be(VolumeSize - 10);
                stream.Position.Should().Be(VolumeSize - 10);
                stream.CanRead.Should().BeTrue();
                stream.CanSeek.Should().BeTrue();
            }

            pool.OpenCount.Should().Be(0);
            ShouldBeHeldByNobody(files);

            streams[0].ReadByte().Should().Be(Content(0)[VolumeSize - 10]);
            pool.OpenCount.Should().Be(1);

            ArchiveVolumeStreams.Dispose(streams);
        }

        [Test]
        public void should_never_hold_more_files_than_the_limit_across_a_set_larger_than_it()
        {
            var files = GivenVolumes(ManyVolumes);
            var pool = new VolumeHandlePool(8);
            var streams = ArchiveVolumeStreams.Open(files, null, pool);

            try
            {
                for (var i = 0; i < streams.Count; i++)
                {
                    ReadAll(streams[i]).Should().Equal(Content(i));

                    pool.OpenCount.Should().BeLessThanOrEqualTo(8);
                }

                // Every volume was read and none disposed: the limit was reached and held.
                pool.PeakOpenCount.Should().Be(8);
            }
            finally
            {
                ArchiveVolumeStreams.Dispose(streams);
            }

            pool.OpenCount.Should().Be(0);
            ShouldBeHeldByNobody(files);
        }

        [Test]
        public void should_carry_on_where_it_stopped_after_the_pool_closed_its_file()
        {
            var files = GivenVolumes(3);
            var pool = new VolumeHandlePool(2);
            var streams = ArchiveVolumeStreams.Open(files, null, pool);

            var first = new byte[30];

            streams[0].Read(first, 0, first.Length).Should().Be(30);

            // Two more volumes in use push the first one out of the pool.
            streams[1].ReadByte();
            streams[2].ReadByte();

            pool.OpenCount.Should().Be(2);
            streams[0].Position.Should().Be(30);

            var rest = ReadAll(streams[0]);

            first.Concat(rest).Should().Equal(Content(0));

            ArchiveVolumeStreams.Dispose(streams);
        }

        [Test]
        public void should_seek_a_stream_that_the_pool_closed()
        {
            var files = GivenVolumes(3);
            var pool = new VolumeHandlePool(2);
            var streams = ArchiveVolumeStreams.Open(files, null, pool);

            streams[0].ReadByte();
            streams[1].ReadByte();
            streams[2].ReadByte();

            streams[0].Seek(40, SeekOrigin.Begin);
            streams[0].Seek(5, SeekOrigin.Current);
            streams[0].ReadByte().Should().Be(Content(0)[45]);

            ArchiveVolumeStreams.Dispose(streams);
        }

        [Test]
        public void should_give_a_patched_volume_its_replacement_bytes_through_the_pool()
        {
            var files = GivenVolumes(3);
            var pool = new VolumeHandlePool(2);
            var patches = new Dictionary<string, List<RarHeaderPatch>>
            {
                [files[1]] = new List<RarHeaderPatch> { new RarHeaderPatch { Offset = 10, Bytes = new byte[] { 0xFF, 0xFF } } }
            };

            var streams = ArchiveVolumeStreams.Open(files, patches, pool);

            ReadAll(streams[0]).Should().Equal(Content(0));

            var patched = Content(1);

            patched[10] = 0xFF;
            patched[11] = 0xFF;

            ReadAll(streams[1]).Should().Equal(patched);
            ReadAll(streams[2]).Should().Equal(Content(2));

            ArchiveVolumeStreams.Dispose(streams);

            pool.OpenCount.Should().Be(0);
            ShouldBeHeldByNobody(files);
        }

        [Test]
        public void should_release_its_file_when_disposed_and_refuse_further_reads()
        {
            var files = GivenVolumes(2);
            var pool = new VolumeHandlePool(4);
            var streams = ArchiveVolumeStreams.Open(files, null, pool);

            streams[0].ReadByte();
            streams[1].ReadByte();
            pool.OpenCount.Should().Be(2);

            streams[0].Dispose();

            pool.OpenCount.Should().Be(1);
            Assert.Throws<ObjectDisposedException>(() => streams[0].ReadByte());

            // Disposing twice is harmless.
            streams[0].Dispose();

            streams[1].Dispose();

            pool.OpenCount.Should().Be(0);
            ShouldBeHeldByNobody(files);
        }

        [Test]
        public void should_not_take_a_slot_from_the_pool_for_a_file_that_cannot_be_opened()
        {
            var files = GivenVolumes(3);
            var pool = new VolumeHandlePool(2);
            var streams = ArchiveVolumeStreams.Open(files, null, pool);

            File.Delete(files[1]);

            streams[0].ReadByte();

            Assert.Throws<FileNotFoundException>(() => streams[1].ReadByte());

            pool.OpenCount.Should().Be(1);

            ArchiveVolumeStreams.Dispose(streams);

            pool.OpenCount.Should().Be(0);
        }

        [Test]
        public void should_dispose_every_stream_even_when_one_fails_to_dispose()
        {
            var files = GivenVolumes(2);
            var pool = new VolumeHandlePool(4);
            var streams = ArchiveVolumeStreams.Open(files, null, pool);

            streams[0].ReadByte();
            streams[1].ReadByte();

            var failing = new ThrowingStream();

            ArchiveVolumeStreams.Dispose(new Stream[] { failing, streams[0], streams[1] });

            failing.Disposed.Should().BeTrue();
            pool.OpenCount.Should().Be(0);
            ShouldBeHeldByNobody(files);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void should_refuse_a_limit_that_leaves_no_room_to_move_between_two_volumes(int limit)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new VolumeHandlePool(limit));
        }

        private sealed class ThrowingStream : MemoryStream
        {
            public bool Disposed { get; private set; }

            protected override void Dispose(bool disposing)
            {
                Disposed = true;

                throw new IOException("The disk went away");
            }
        }
    }
}
