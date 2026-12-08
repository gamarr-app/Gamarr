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
    public class ArchiveVolumesFixture : CoreTest
    {
        private static string[] InFolder(params string[] names)
        {
            return names.Select(n => Path.Combine("downloads", "Game", n)).ToArray();
        }

        private static string Names(IEnumerable<string> paths)
        {
            return string.Join(" ", paths.Select(Path.GetFileName));
        }

        [TestCase("Game.part01.rar")]
        [TestCase("Game.PART1.RAR")]
        [TestCase("Game.part002.rar")]
        [TestCase("Game.7z.001")]
        [TestCase("Game.zip.012")]
        [TestCase("Game.rar.001")]
        [TestCase("Game.r00")]
        [TestCase("Game.R57")]
        [TestCase("Game.z01")]
        [TestCase("some/folder/Game.v1.2.part03.rar")]
        public void should_recognise_a_volume_by_its_name(string path)
        {
            ArchiveVolumes.IsVolumeFileName(path).Should().BeTrue();
        }

        [TestCase("Game.rar")]
        [TestCase("Game.zip")]
        [TestCase("Game.7z")]
        [TestCase("Game.iso")]
        [TestCase("Game.v1.001")]
        [TestCase("Game.bin.001")]
        [TestCase("Game.001")]
        [TestCase("Game.part.rar")]
        [TestCase("Game.rar.bak")]
        [TestCase("Game.s00")]
        [TestCase("")]
        [TestCase(null)]
        public void should_not_take_other_files_for_volumes(string path)
        {
            ArchiveVolumes.IsVolumeFileName(path).Should().BeFalse();
        }

        [Test]
        public void should_group_a_part_numbered_rar_set()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.part03.rar", "Game.part01.rar", "Game.part02.rar", "Game.sfv", "Game.nfo"));

            sets.Should().ContainSingle();
            sets[0].Layout.Should().Be(ArchiveVolumeLayout.RarPart);
            sets[0].IsComplete.Should().BeTrue();
            Path.GetFileName(sets[0].FirstVolume).Should().Be("Game.part01.rar");
            Names(sets[0].Volumes).Should().Be("Game.part01.rar Game.part02.rar Game.part03.rar");
        }

        [Test]
        public void should_group_an_old_style_rar_set_with_the_rar_first()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.r01", "Game.rar", "Game.r00", "Game.r02"));

            sets.Should().ContainSingle();
            sets[0].Layout.Should().Be(ArchiveVolumeLayout.RarOld);
            sets[0].IsComplete.Should().BeTrue();
            Path.GetFileName(sets[0].FirstVolume).Should().Be("Game.rar");
            Names(sets[0].Volumes).Should().Be("Game.rar Game.r00 Game.r01 Game.r02");
        }

        [Test]
        public void should_carry_an_old_style_rar_set_on_past_r99()
        {
            var names = new[] { "Game.rar" }
                .Concat(Enumerable.Range(0, 100).Select(i => $"Game.r{i:D2}"))
                .Concat(new[] { "Game.s00", "Game.s01" })
                .ToArray();

            var sets = ArchiveVolumes.Find(InFolder(names));

            sets.Should().ContainSingle();
            sets[0].IsComplete.Should().BeTrue();
            sets[0].Volumes.Should().HaveCount(103);
        }

        [Test]
        public void should_group_raw_split_pieces_by_their_inner_extension()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.7z.002", "Game.7z.001", "Game.zip.001", "Game.7z.003"));

            sets.Should().HaveCount(2);

            var sevenZip = sets.Single(s => Path.GetFileName(s.FirstVolume) == "Game.7z.001");

            sevenZip.Layout.Should().Be(ArchiveVolumeLayout.SplitFile);
            Names(sevenZip.Volumes).Should().Be("Game.7z.001 Game.7z.002 Game.7z.003");
        }

        [Test]
        public void should_put_the_zip_first_in_a_spanned_zip_set()
        {
            // name.zip holds the end of the archive, but it is the file the
            // reader opens first and the one that stands for the set.
            var sets = ArchiveVolumes.Find(InFolder("Game.z02", "Game.zip", "Game.z01"));

            sets.Should().ContainSingle();
            sets[0].Layout.Should().Be(ArchiveVolumeLayout.ZipOld);
            sets[0].IsComplete.Should().BeTrue();
            Path.GetFileName(sets[0].FirstVolume).Should().Be("Game.zip");
            Names(sets[0].Volumes).Should().Be("Game.zip Game.z01 Game.z02");
        }

        [TestCase("Game.rar")]
        [TestCase("Game.zip")]
        [TestCase("Game.7z")]
        public void should_not_make_a_set_of_a_lone_archive(string name)
        {
            ArchiveVolumes.Find(InFolder(name, "Game.nfo")).Should().BeEmpty();
        }

        [Test]
        public void should_not_make_a_set_of_a_stray_s_numbered_file()
        {
            ArchiveVolumes.Find(InFolder("Level.s00", "Level.s01")).Should().BeEmpty();
        }

        [Test]
        public void should_name_the_volume_missing_from_the_middle_of_a_set()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.part01.rar", "Game.part02.rar", "Game.part04.rar", "Game.part05.rar"));

            sets[0].IsComplete.Should().BeFalse();
            sets[0].MissingVolumes.Should().Equal("Game.part03.rar");
            sets[0].Volumes.Should().HaveCount(4);
        }

        [Test]
        public void should_keep_the_padding_the_set_already_uses_when_naming_a_missing_volume()
        {
            var names = Enumerable.Range(1, 12).Where(i => i != 10).Select(i => $"Game.part{i:D2}.rar").ToArray();

            ArchiveVolumes.Find(InFolder(names))[0].MissingVolumes.Should().Equal("Game.part10.rar");
        }

        [Test]
        public void should_report_the_first_volume_as_missing_when_only_later_ones_arrived()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.part02.rar", "Game.part03.rar"));

            sets[0].IsComplete.Should().BeFalse();
            sets[0].MissingVolumes.Should().Equal("Game.part01.rar");
            Path.GetFileName(sets[0].FirstVolume).Should().Be("Game.part01.rar");
            sets[0].Volumes.Should().HaveCount(2);
        }

        [Test]
        public void should_report_a_missing_rar_when_only_the_r_files_arrived()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.r00", "Game.r01"));

            sets[0].MissingVolumes.Should().Equal("Game.rar");
        }

        [Test]
        public void should_report_a_missing_zip_when_only_the_z_files_arrived()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.z01", "Game.z02"));

            sets[0].MissingVolumes.Should().Equal("Game.zip");
            Path.GetFileName(sets[0].FirstVolume).Should().Be("Game.zip");
        }

        [Test]
        public void should_name_missing_raw_pieces_with_three_digits()
        {
            var sets = ArchiveVolumes.Find(InFolder("Game.7z.001", "Game.7z.003"));

            sets[0].MissingVolumes.Should().Equal("Game.7z.002");
        }

        [Test]
        public void should_keep_sets_of_different_names_and_folders_apart()
        {
            var sets = ArchiveVolumes.Find(new[]
            {
                Path.Combine("a", "Game.part01.rar"),
                Path.Combine("a", "Game.part02.rar"),
                Path.Combine("b", "Game.part01.rar"),
                Path.Combine("a", "Other.part01.rar")
            });

            sets.Should().HaveCount(3);
            sets.Count(s => s.Volumes.Count == 2).Should().Be(1);
        }

        [Test]
        public void should_ignore_a_volume_number_that_cannot_be_one()
        {
            // A number that does not fit in an int, or is zero, is not a volume
            // number, and must not make the gap search run for ever.
            ArchiveVolumes.Find(InFolder("Game.part99999999999.rar")).Should().BeEmpty();
            ArchiveVolumes.Find(InFolder("Game.part00.rar")).Should().BeEmpty();
            ArchiveVolumes.Find(InFolder("Game.7z.000")).Should().BeEmpty();
        }

        [Test]
        public void should_list_every_volume_but_the_first_as_a_fragment()
        {
            var fragments = ArchiveVolumes.GetNonFirstVolumes(InFolder(
                "Game.part01.rar",
                "Game.part02.rar",
                "Game.part03.rar",
                "Other.rar",
                "Other.r00",
                "Other.r01",
                "Zip.zip",
                "Zip.z01",
                "Plain.rar",
                "Game.nfo"));

            Names(fragments.OrderBy(f => f)).Should().Be("Game.part02.rar Game.part03.rar Other.r00 Other.r01 Zip.z01");
        }

        [Test]
        public void should_list_all_volumes_as_fragments_when_the_first_is_missing()
        {
            ArchiveVolumes.GetNonFirstVolumes(InFolder("Game.part02.rar", "Game.part03.rar")).Should().HaveCount(2);
        }

        [Test]
        public void should_read_a_null_or_blank_path_as_no_volume()
        {
            ArchiveVolumes.Find(new[] { null, "", "  " }).Should().BeEmpty();
        }
    }
}
