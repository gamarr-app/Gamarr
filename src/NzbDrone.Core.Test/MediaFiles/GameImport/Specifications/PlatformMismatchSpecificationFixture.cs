using FluentAssertions;
using NUnit.Framework;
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
    public class PlatformMismatchSpecificationFixture : CoreTest<PlatformMismatchSpecification>
    {
        private static LocalGame Make(PlatformFamily gamePlatform, PlatformFamily filePlatform, string file = "Game.bin")
        {
            return new LocalGame
            {
                Path = (@"C:\Test\Downloads\" + file).AsOsAgnostic(),
                Game = new Game { Platform = gamePlatform },
                FileGameInfo = new ParsedGameInfo { Platform = filePlatform }
            };
        }

        [Test]
        public void should_reject_switch_2_release_for_switch_entry()
        {
            var decision = Subject.IsSatisfiedBy(Make(PlatformFamily.NintendoSwitch, PlatformFamily.NintendoSwitch2), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.PlatformMismatch);
        }

        [Test]
        public void should_reject_console_release_for_pc_entry()
        {
            Subject.IsSatisfiedBy(Make(PlatformFamily.PC, PlatformFamily.NintendoSwitch), null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_accept_same_platform()
        {
            Subject.IsSatisfiedBy(Make(PlatformFamily.NintendoSwitch, PlatformFamily.NintendoSwitch), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_generic_family_tag_for_a_specific_entry()
        {
            Subject.IsSatisfiedBy(Make(PlatformFamily.NintendoSwitch, PlatformFamily.Nintendo), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_pc_family_variants()
        {
            Subject.IsSatisfiedBy(Make(PlatformFamily.PC, PlatformFamily.Linux), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_untagged_release()
        {
            Subject.IsSatisfiedBy(Make(PlatformFamily.NintendoSwitch, PlatformFamily.Unknown), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_entry_without_platform()
        {
            Subject.IsSatisfiedBy(Make(PlatformFamily.Unknown, PlatformFamily.NintendoSwitch2), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_detect_platform_from_folder_name_when_file_is_untagged()
        {
            var localGame = Make(PlatformFamily.NintendoSwitch, PlatformFamily.Unknown);
            localGame.FolderGameInfo = new ParsedGameInfo { Platform = PlatformFamily.NintendoSwitch2 };

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeFalse();
        }

        // The live import: /data/Downloads/complete/Unrailed-RUNE, whose only file
        // rune-unrailed.iso names nothing, went into the Switch entry.
        [Test]
        public void should_reject_a_pc_scene_group_release_folder_for_a_switch_entry()
        {
            var localGame = Make(PlatformFamily.NintendoSwitch, PlatformFamily.Unknown, "Unrailed-RUNE");

            var decision = Subject.IsSatisfiedBy(localGame, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.PlatformMismatch);
        }

        [Test]
        public void should_reject_a_pc_scene_group_folder_name_for_a_switch_entry_when_the_path_is_not_the_folder()
        {
            var localGame = Make(PlatformFamily.NintendoSwitch, PlatformFamily.Unknown, "rune-unrailed.iso");
            localGame.FolderGameInfo = Parser.Parser.ParseGameTitle("Unrailed-RUNE");

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeFalse();
        }

        [TestCase(PlatformFamily.PC)]
        [TestCase(PlatformFamily.Linux)]
        [TestCase(PlatformFamily.Unknown)]
        public void should_accept_a_pc_scene_group_release_for_pc_family_and_agnostic_entries(PlatformFamily entryPlatform)
        {
            Subject.IsSatisfiedBy(Make(entryPlatform, PlatformFamily.Unknown, "Unrailed-RUNE"), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_detect_platform_from_archive_entry_name()
        {
            var localGame = Make(PlatformFamily.PC, PlatformFamily.Unknown, "Game.7z");
            localGame.ArchiveInspection = new GameArchiveInspection { ArchivePath = localGame.Path, EntryName = "Game [NSW].nsp" };

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_detect_platform_from_raw_file_name_when_parse_dropped_it()
        {
            var localGame = Make(PlatformFamily.NintendoSwitch, PlatformFamily.Unknown, "Metroid.Prime.4.Beyond.NSW2-GRP.nsp");

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_nup_file_for_switch_entry()
        {
            // #278: a .nup is a Switch 2-only container, so even an otherwise
            // untagged file must not land on the Switch entry.
            var localGame = Make(PlatformFamily.NintendoSwitch, PlatformFamily.Unknown, "Mario Kart World [0100ABC000000000][v0].nup");

            var decision = Subject.IsSatisfiedBy(localGame, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.PlatformMismatch);
        }

        [Test]
        public void should_accept_nup_file_for_switch_2_entry()
        {
            var localGame = Make(PlatformFamily.NintendoSwitch2, PlatformFamily.Unknown, "Mario Kart World [0100ABC000000000][v0].nup");

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_detect_switch_2_from_nup_archive_entry()
        {
            var localGame = Make(PlatformFamily.NintendoSwitch, PlatformFamily.Unknown, "Mario Kart World.7z");
            localGame.ArchiveInspection = new GameArchiveInspection { ArchivePath = localGame.Path, EntryName = "Mario Kart World.nup" };

            PlatformMismatchSpecification.DetectPlatform(localGame).Should().Be(PlatformFamily.NintendoSwitch2);
            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_prefer_raw_file_name_over_less_specific_parsed_platform()
        {
            // The parser can strip the NSW2 tag and still call it a Switch
            // release from the .nsp extension alone.
            var localGame = Make(PlatformFamily.NintendoSwitch, PlatformFamily.NintendoSwitch, "Metroid.Prime.4.Beyond.NSW2-GRP.nsp");

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeFalse();
        }
    }
}
