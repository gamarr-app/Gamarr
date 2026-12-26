using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class PlatformFilesSpecificationFixture : CoreTest<PlatformFilesSpecification>
    {
        private const string Folder = @"C:\Test\Downloads\Unrailed-RUNE";

        private static string InFolder(string file)
        {
            return (Folder + @"\" + file).AsOsAgnostic();
        }

        private static LocalGame GivenFile(PlatformFamily platform, string file)
        {
            return new LocalGame
            {
                Path = (@"C:\Test\Downloads\" + file).AsOsAgnostic(),
                Game = new Game { Platform = platform }
            };
        }

        private LocalGame GivenFolder(PlatformFamily platform, params string[] files)
        {
            var folder = Folder.AsOsAgnostic();
            var paths = new List<string>();

            foreach (var file in files)
            {
                paths.Add(InFolder(file));
            }

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(folder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(folder, true))
                  .Returns(paths);

            return new LocalGame { Path = folder, Game = new Game { Platform = platform } };
        }

        [Test]
        public void should_reject_the_pc_iso_folder_that_reached_a_switch_entry()
        {
            var localGame = GivenFolder(PlatformFamily.NintendoSwitch, "rune-unrailed.iso", "rune.nfo", "rune.sfv");

            var decision = Subject.IsSatisfiedBy(localGame, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.PlatformFiles);
            decision.Message.Should().Be("Release contains PC files ('.iso'), not NintendoSwitch");
        }

        [TestCase("setup.exe")]
        [TestCase("Setup.MSI")]
        [TestCase(@"Game\game.iso")]
        public void should_reject_a_folder_of_pc_payloads_for_a_switch_entry(string file)
        {
            Subject.IsSatisfiedBy(GivenFolder(PlatformFamily.NintendoSwitch, file, "readme.txt"), null).Accepted.Should().BeFalse();
        }

        [TestCase(PlatformFamily.NintendoSwitch2)]
        [TestCase(PlatformFamily.Nintendo3DS)]
        [TestCase(PlatformFamily.NintendoWiiU)]
        public void should_judge_every_platform_that_has_a_file_format_of_its_own(PlatformFamily platform)
        {
            Subject.IsSatisfiedBy(GivenFolder(platform, "game.iso"), null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_a_loose_iso_for_a_switch_entry()
        {
            Subject.IsSatisfiedBy(GivenFile(PlatformFamily.NintendoSwitch, "rune-unrailed.iso"), null).Accepted.Should().BeFalse();
        }

        [TestCase("Unrailed [0100ABC000][v0].nsp")]
        [TestCase("Unrailed.nsz")]
        [TestCase("Unrailed.xci")]
        [TestCase("Unrailed.XCZ")]
        public void should_accept_a_folder_with_a_switch_file(string file)
        {
            Subject.IsSatisfiedBy(GivenFolder(PlatformFamily.NintendoSwitch, file, "readme.txt"), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_switch_file_that_ships_with_a_stray_installer()
        {
            Subject.IsSatisfiedBy(GivenFolder(PlatformFamily.NintendoSwitch, "installer.exe", @"Game\Unrailed.nsp"), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_loose_switch_file()
        {
            Subject.IsSatisfiedBy(GivenFile(PlatformFamily.NintendoSwitch, "Unrailed.nsp"), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_folder_with_no_pc_payload_and_no_console_file()
        {
            Subject.IsSatisfiedBy(GivenFolder(PlatformFamily.NintendoSwitch, "readme.txt", "game.dat"), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_an_empty_folder()
        {
            Subject.IsSatisfiedBy(GivenFolder(PlatformFamily.NintendoSwitch), null).Accepted.Should().BeTrue();
        }

        [TestCase(PlatformFamily.PC)]
        [TestCase(PlatformFamily.Linux)]
        [TestCase(PlatformFamily.Unknown)]
        public void should_not_judge_pc_family_and_platformless_entries(PlatformFamily platform)
        {
            Subject.IsSatisfiedBy(GivenFolder(platform, "rune-unrailed.iso", "setup.exe"), null).Accepted.Should().BeTrue();
        }

        // A PlayStation or Wii disc is an iso too, and no format of its own is known for them.
        [TestCase(PlatformFamily.PlayStation)]
        [TestCase(PlatformFamily.SonyPS3)]
        [TestCase(PlatformFamily.NintendoWii)]
        [TestCase(PlatformFamily.Xbox)]
        public void should_not_judge_platforms_without_a_known_file_format(PlatformFamily platform)
        {
            Subject.IsSatisfiedBy(GivenFolder(platform, "game.iso"), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_not_judge_an_entry_that_has_no_game()
        {
            Subject.IsSatisfiedBy(new LocalGame { Path = InFolder("game.iso") }, null).Accepted.Should().BeTrue();
        }

        // The peek has already vetted the archive: a console entry only gets one that holds a ROM.
        [Test]
        public void should_leave_an_inspected_archive_to_the_archive_checks()
        {
            var localGame = GivenFile(PlatformFamily.NintendoSwitch, "Unrailed.7z");
            localGame.ArchiveInspection = new GameArchiveInspection { ArchivePath = localGame.Path, EntryName = "Unrailed.nsp" };

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeTrue();

            Mocker.GetMock<IDiskProvider>().Verify(v => v.GetFiles(It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [TestCase("setup.exe", false)]
        [TestCase("code/game.rpx", true)]
        public void should_judge_a_whole_archive_by_the_files_inside_it(string entry, bool accepted)
        {
            var localGame = GivenFile(PlatformFamily.NintendoWiiU, "Unrailed.7z");
            localGame.ArchiveInspection = new GameArchiveInspection
            {
                ArchivePath = localGame.Path,
                ExtractWholeArchive = true,
                EntryNames = new List<string> { entry, "readme.txt" }
            };

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().Be(accepted);
        }

        [Test]
        public void should_leave_an_archive_that_could_not_be_inspected_to_the_archive_checks()
        {
            Subject.IsSatisfiedBy(GivenFile(PlatformFamily.NintendoSwitch, "Unrailed.7z"), null).Accepted.Should().BeTrue();
        }
    }
}
