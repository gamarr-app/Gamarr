using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.Archives
{
    [TestFixture]
    public class StoredRarReaderFixture : CoreTest
    {
        // Rar3.stored.* is written by Files/Volumes/MakeStoredRar.py: a 65 byte
        // readme that records its size, and flt-test.iso, 25000 bytes that do not
        // record theirs, running through four volumes. 7-Zip extracts the set and
        // checks every CRC; unar fails on the ISO the way the RAR reader does.
        private const string IsoSha256 = "5882f689b055023a575485b9e070ce15deb02b4bce426fa5e5e153a4a300deea";
        private const long IsoCrc = 0x24EF909A;
        private const long IsoSize = 25000;

        private string[] GivenVolumes(string prefix)
        {
            var files = Directory.GetFiles(GetTestPath("Files/Volumes"), prefix + "*");

            return ArchiveVolumes.Find(files).Single().Volumes.ToArray();
        }

        [Test]
        public void should_find_the_stored_file_that_records_no_size_and_size_it_by_its_volumes()
        {
            var entries = StoredRarReader.ReadUnknownSizeEntries(GivenVolumes("Rar3.stored."));

            // The readme records its size, so it is not for this to report.
            var entry = entries.Should().ContainSingle().Which;

            entry.Size.Should().Be(IsoSize);
            entry.Crc.Should().Be(IsoCrc);
            entry.Parts.Should().HaveCount(4);
        }

        [Test]
        public void should_read_the_file_back_across_every_volume()
        {
            var entry = StoredRarReader.ReadUnknownSizeEntries(GivenVolumes("Rar3.stored.")).Single();

            using (var stream = entry.Open())
            {
                var bytes = new MemoryStream();

                stream.CopyTo(bytes);

                bytes.Length.Should().Be(IsoSize);
                Convert.ToHexString(SHA256.HashData(bytes.ToArray())).ToLowerInvariant().Should().Be(IsoSha256);
            }
        }

        [Test]
        public void should_not_report_files_that_record_their_size()
        {
            StoredRarReader.ReadUnknownSizeEntries(GivenVolumes("Rar2.multi.")).Should().BeEmpty();
        }

        [Test]
        public void should_not_report_a_compressed_file_that_records_no_size()
        {
            // Its bytes are not the file's, so reading them back would be garbage.
            StoredRarReader.ReadUnknownSizeEntries(GivenVolumes("Rar2.unknownsize.")).Should().BeEmpty();
        }

        [Test]
        public void should_not_report_a_set_that_is_not_rar_1_5_to_4()
        {
            StoredRarReader.ReadUnknownSizeEntries(GivenVolumes("Rar5.multi.")).Should().BeEmpty();
        }

        [Test]
        public void should_not_report_a_file_whose_last_volume_is_missing()
        {
            var volumes = GivenVolumes("Rar3.stored.");

            StoredRarReader.ReadUnknownSizeEntries(volumes.Take(volumes.Length - 1)).Should().BeEmpty();
        }

        [Test]
        public void should_not_report_anything_from_a_volume_whose_header_is_damaged()
        {
            var folder = Path.Combine(TempFolder, "Release");

            Directory.CreateDirectory(folder);

            var volumes = GivenVolumes("Rar3.stored.")
                .Select(v => Path.Combine(folder, Path.GetFileName(v)))
                .ToArray();

            foreach (var volume in Directory.GetFiles(GetTestPath("Files/Volumes"), "Rar3.stored.*"))
            {
                File.Copy(volume, Path.Combine(folder, Path.GetFileName(volume)));
            }

            // The name of the file in its header, past the 32 byte header and the
            // 8 byte high sizes: the header checksum no longer holds.
            var bytes = File.ReadAllBytes(volumes[1]);

            bytes[20 + 40 + 2] ^= 0xFF;
            File.WriteAllBytes(volumes[1], bytes);

            StoredRarReader.ReadUnknownSizeEntries(volumes).Should().BeEmpty();
        }
    }
}
