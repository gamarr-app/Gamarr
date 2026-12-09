using System.IO;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.Archives
{
    [TestFixture]
    public class RarVolumeWalkerFixture : CoreTest
    {
        // Rar3.stored.* is written by Files/Volumes/MakeStoredRar.py: a 65 byte
        // readme that records its size, and flt-test.iso, 25000 bytes that do not
        // record theirs, running through four volumes. Rar4.unknownsize.* is the
        // compressed (RAR 3.x) Rar4 test set of the SharpCompress project with every
        // size field made all ones by MakeUnknownSizeRar.py: exe/test.exe,
        // jpg/test.jpg and a text file through seven volumes.
        private string[] GivenVolumes(string prefix)
        {
            var files = Directory.GetFiles(GetTestPath("Files/Volumes"), prefix + "*");

            return ArchiveVolumes.Find(files).Single().Volumes.ToArray();
        }

        private string[] GivenCopiedVolumes(string prefix)
        {
            var folder = Path.Combine(TempFolder, "Release");

            Directory.CreateDirectory(folder);

            foreach (var volume in Directory.GetFiles(GetTestPath("Files/Volumes"), prefix + "*"))
            {
                File.Copy(volume, Path.Combine(folder, Path.GetFileName(volume)));
            }

            return ArchiveVolumes.Find(Directory.GetFiles(folder)).Single().Volumes.ToArray();
        }

        [Test]
        public void should_size_a_stored_file_that_records_no_size_by_its_volumes()
        {
            var layout = RarVolumeWalker.Read(GivenVolumes("Rar3.stored."));

            layout.Problem.Should().BeNull();
            layout.Files.Should().HaveCount(2);

            var iso = layout.Files.Single(f => f.SizeUnknown);

            iso.IsStored.Should().BeTrue();
            iso.IsComplete.Should().BeTrue();
            iso.PackedSize.Should().Be(25000);
            iso.Crc.Should().Be(0x24EF909A);

            // The readme records its size and is not for this to worry about.
            layout.Files.Single(f => !f.SizeUnknown).PackedSize.Should().Be(65);
        }

        [Test]
        public void should_correct_the_header_of_every_part_of_a_file_whose_size_reads_as_minus_one()
        {
            var layout = RarVolumeWalker.Read(GivenVolumes("Rar3.stored."));

            // The ISO runs through all four volumes, the readme in the first does not need it.
            layout.Patches.Should().HaveCount(4);

            foreach (var patch in layout.Patches.Values.Select(p => p.Single()))
            {
                // The unpacked size is the largest size, whatever it was.
                patch.Bytes.Skip(11).Take(4).Should().Equal(0xFF, 0xFF, 0xFF, 0xFF);
                patch.Bytes.Skip(36).Take(4).Should().Equal(0xFF, 0xFF, 0xFF, 0x7F);
            }
        }

        [Test]
        public void should_find_a_compressed_file_that_records_no_size_through_every_volume()
        {
            var layout = RarVolumeWalker.Read(GivenVolumes("Rar4.unknownsize."));

            layout.Problem.Should().BeNull();
            layout.Files.Should().HaveCount(3);
            layout.Files.Should().OnlyContain(f => f.SizeUnknown && !f.IsStored && f.IsComplete && !f.IsSolid && f.UnpackVersion == 29);
            layout.Files.Select(f => f.PackedSize).Should().Equal(18037L, 38973L, 2729L);
            layout.Files.Select(f => f.Crc).Should().Equal(0xCFB109C8L, 0x088814E3L, 0x9BD160FAL);
            layout.Patches.Should().HaveCount(7);
        }

        [Test]
        public void should_leave_a_size_alone_that_the_reader_already_reads_as_unknown()
        {
            // No large file flag, only the low half all ones: the reader takes that
            // for the largest size by itself and needs no correction.
            var layout = RarVolumeWalker.Read(new[] { Path.Combine(GetTestPath("Files/Volumes"), "Rar4.nolarge.rar") });

            layout.Problem.Should().BeNull();
            layout.Files.Should().HaveCount(3);
            layout.Files.Should().OnlyContain(f => f.SizeUnknown);
            layout.Patches.Should().BeEmpty();
        }

        [Test]
        public void should_not_report_files_that_record_their_size()
        {
            var layout = RarVolumeWalker.Read(GivenVolumes("Rar2.multi."));

            layout.Problem.Should().BeNull();
            layout.Files.Should().NotBeEmpty();
            layout.Files.Should().OnlyContain(f => !f.SizeUnknown);
            layout.Patches.Should().BeEmpty();
        }

        [Test]
        public void should_know_a_compressed_file_is_not_stored_and_which_version_it_needs()
        {
            var layout = RarVolumeWalker.Read(GivenVolumes("Rar2.multi."));

            layout.Files.Should().OnlyContain(f => !f.IsStored && f.UnpackVersion == 20);
        }

        [Test]
        public void should_not_walk_a_rar_5_set()
        {
            var layout = RarVolumeWalker.Read(GivenVolumes("Rar5.multi."));

            layout.IsRar5.Should().BeTrue();
            layout.Problem.Should().BeNull();
            layout.Files.Should().BeEmpty();
        }

        [Test]
        public void should_say_a_file_is_not_complete_when_the_last_volume_is_missing()
        {
            var volumes = GivenVolumes("Rar3.stored.");

            var layout = RarVolumeWalker.Read(volumes.Take(volumes.Length - 1));

            layout.Problem.Should().BeNull();
            layout.Files.Single(f => f.SizeUnknown).IsComplete.Should().BeFalse();
        }

        [Test]
        public void should_name_the_volume_whose_header_is_damaged()
        {
            var volumes = GivenCopiedVolumes("Rar3.stored.");

            // The name of the file in its header, past the 32 byte header and the
            // 8 byte high sizes: the header checksum no longer holds.
            var bytes = File.ReadAllBytes(volumes[1]);

            bytes[20 + 40 + 2] ^= 0xFF;
            File.WriteAllBytes(volumes[1], bytes);

            var layout = RarVolumeWalker.Read(volumes);

            layout.Problem.Should().Contain("Rar3.stored.r00");
            layout.Problem.Should().Contain("CRC");
        }

        [Test]
        public void should_name_the_volume_that_is_not_a_rar_volume()
        {
            var volumes = GivenCopiedVolumes("Rar3.stored.");

            File.WriteAllBytes(volumes[2], new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });

            var layout = RarVolumeWalker.Read(volumes);

            layout.Problem.Should().Contain("Rar3.stored.r01");
            layout.Problem.Should().Contain("RAR marker");
        }

        [Test]
        public void should_name_the_volume_that_is_cut_short()
        {
            var volumes = GivenCopiedVolumes("Rar3.stored.");

            File.WriteAllBytes(volumes[1], File.ReadAllBytes(volumes[1]).Take(3000).ToArray());

            var layout = RarVolumeWalker.Read(volumes);

            layout.Problem.Should().Contain("Rar3.stored.r00");
            layout.Problem.Should().Contain("truncated");
        }

        [TestCase(-1L, true)]
        [TestCase(long.MaxValue, true)]
        [TestCase(0x7FFFFFFF00000000L, true)]
        [TestCase(0L, false)]
        [TestCase(25000L, false)]

        // 4 GiB - 1 and 8 GiB - 1: all ones in the low half of a size whose high
        // half is known are sizes, not markers.
        [TestCase(0xFFFFFFFFL, false)]
        [TestCase(0x1FFFFFFFFL, false)]
        public void should_tell_a_size_from_the_marker_for_no_size(long size, bool unknown)
        {
            RarVolumeWalker.IsUnknownSize(size).Should().Be(unknown);
        }
    }
}
