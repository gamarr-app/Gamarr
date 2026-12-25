using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class PlatformParserFixture : CoreTest
    {
        [TestCase("Portal 2 (2011) [Ps3][EUR FREE][MULTi5]", PlatformFamily.SonyPS3, "PS3")]
        [TestCase("Game Title 2023 PS3 EUR ISO", PlatformFamily.SonyPS3, "PS3")]
        [TestCase("Game.Title.2023.PlayStation3.EUR.ISO", PlatformFamily.SonyPS3, "PS3")]
        [TestCase("Game Title (2023) [PS4] [USA]", PlatformFamily.SonyPS4, "PS4")]
        [TestCase("Game.Title.2023.PS5.EUR.PKG", PlatformFamily.SonyPS5, "PS5")]
        [TestCase("Game Title PlayStation 5", PlatformFamily.SonyPS5, "PS5")]
        [TestCase("Game Title PlayStation 4", PlatformFamily.SonyPS4, "PS4")]
        [TestCase("Game Title [PS4/PS5]", PlatformFamily.PlayStation, "PS4/PS5")]
        [TestCase("Game Title PS4 PS5", PlatformFamily.PlayStation, "PS4/PS5")]
        [TestCase("Game Title (PS4/5)", PlatformFamily.PlayStation, "PS4/PS5")]
        [TestCase("Game Title PlayStation 5 & 4", PlatformFamily.PlayStation, "PS4/PS5")]
        [TestCase("Game Title [PS3/PS4]", PlatformFamily.PlayStation, "PS3/PS4")]
        [TestCase("Game Title PS5 PS3", PlatformFamily.PlayStation, "PS3/PS5")]
        [TestCase("Game Title (PS3/4)", PlatformFamily.PlayStation, "PS3/PS4")]
        [TestCase("Game Title PS3/4/5", PlatformFamily.PlayStation, "PS3/PS4/PS5")]
        [TestCase("Game Title 2023 PSVita USA VPK", PlatformFamily.SonyPSVita, "PS Vita")]
        [TestCase("Game.Title.2023.PSP.EUR.ISO", PlatformFamily.SonyPSP, "PSP")]
        public void should_parse_playstation_platform(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        [TestCase("Game Title 2023 Xbox Series X", PlatformFamily.Xbox, "Xbox Series X")]
        [TestCase("Game.Title.2023.XSX.USA", PlatformFamily.Xbox, "Xbox Series X")]
        [TestCase("Game Title (2023) [Xbox One]", PlatformFamily.Xbox, "Xbox One")]
        [TestCase("Game.Title.2023.XBONE.USA", PlatformFamily.Xbox, "Xbox One")]
        [TestCase("Game Title 2023 Xbox 360 JTAG RGH", PlatformFamily.Xbox, "Xbox 360")]
        [TestCase("Game.Title.2023.X360.USA.ISO", PlatformFamily.Xbox, "Xbox 360")]
        public void should_parse_xbox_platform(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        [TestCase("Game Title 2025 Switch 2 NSP", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game.Title.2025.Switch2.USA.XCI", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title (2025) [Nintendo Switch 2]", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game.Title.2025.NSW2.USA", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title 2025 [NS2]", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title 2025 NS2 NSZ", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title 2025 [NUP]", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title 2025 NUP MULTi10", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title 2025 Switch NUP", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("[Nintendo Switch] Game Title [NUP][ENG]", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Natural Selection 2 NS2 PC GOG", PlatformFamily.Unknown, null)]
        [TestCase("Game Title 2023 Switch 2023 NSP", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game Title 2023 Switch NSP", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game.Title.2023.NSW.USA.XCI", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game Title (2023) [Nintendo Switch]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game.Title.2023.WiiU.USA.WUX", PlatformFamily.NintendoWiiU, "Wii U")]
        [TestCase("Game Title 2023 Wii ISO PAL", PlatformFamily.NintendoWii, "Wii")]
        [TestCase("Game.Title.2023.3DS.USA.CIA", PlatformFamily.Nintendo3DS, "3DS")]
        [TestCase("Game Title 2023 NDS USA ROM", PlatformFamily.NintendoDS, "NDS")]
        [TestCase("Game Title 2023 GBA USA ROM", PlatformFamily.NintendoGBA, "GBA")]
        [TestCase("Game Title 2023 Game Boy Advance USA ROM", PlatformFamily.NintendoGBA, "GBA")]
        [TestCase("Game Title 2023 GBC USA ROM", PlatformFamily.NintendoGBC, "GBC")]
        [TestCase("Game Title 2023 Game Boy Color USA ROM", PlatformFamily.NintendoGBC, "GBC")]
        [TestCase("Game Title 2023 GB USA ROM", PlatformFamily.NintendoGB, "GB")]
        [TestCase("Game Title 2023 Game Boy USA ROM", PlatformFamily.NintendoGB, "GB")]
        [TestCase("Pokemon Red (GB)", PlatformFamily.NintendoGB, "GB")]
        [TestCase("Pokemon Red [GB]", PlatformFamily.NintendoGB, "GB")]
        [TestCase("Pokemon Red (GB) (From 1 MB)", PlatformFamily.NintendoGB, "GB")]
        public void should_parse_nintendo_platform(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        [TestCase("Portal 2 2011 MAC", PlatformFamily.Mac, "Mac")]
        [TestCase("Game.Title.2023.macOS.DMG", PlatformFamily.Mac, "Mac")]
        [TestCase("Game Title (2023) [MAC]", PlatformFamily.Mac, "Mac")]
        [TestCase("Game.Title.2023.OSX.DMG", PlatformFamily.Mac, "Mac")]
        public void should_parse_mac_platform(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        [TestCase("Game.Title.2023.Linux.tar.gz", PlatformFamily.Linux, "Linux")]
        [TestCase("Game Title 2023 [Linux]", PlatformFamily.Linux, "Linux")]
        public void should_parse_linux_platform(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        [TestCase("Game.Title.2023.CODEX")]
        [TestCase("Game Title 2023 GOG")]
        [TestCase("Game.Title.2023.FitGirl.Repack")]
        [TestCase("Game Title (2023) MULTI5")]
        [TestCase("Cyberpunk 2077 - Ultimate Edition (v2.3 + All DLCs + Dev Tools + Bonus Content + MULTi19) (From 71.1 GB) (Ultra-Fast Install) [DODI Repack]")]
        [TestCase("Game Title (From 4.2 GB) [DODI Repack]")]
        [TestCase("Game Title (71GB) Repack")]
        [TestCase("Game Title 71 GB Repack")]
        [TestCase("Game Title 1,5 GB Repack")]
        [TestCase("Game Title 12 XB Repack")]
        public void should_return_unknown_for_pc_releases(string postTitle)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(PlatformFamily.Unknown);
            resultString.Should().BeNull();
        }

        // A scene group that releases for PC only says the platform when the name
        // carries no tag. Both names are the live releases that reached Switch
        // entries as "Unrailed!" and "Moving Out 2".
        [TestCase("Unrailed-RUNE")]
        [TestCase("Moving Out 2-RUNE")]
        [TestCase("Unrailed-RUNE.iso")]
        [TestCase("Cyberpunk.2077.v2.1-CODEX")]
        [TestCase("Elden.Ring.v1.17.2-rune")]
        [TestCase("The.Settlers.3.Ultimate.Collection.v1.60.Win11.GOG-DINOByTES")]
        [TestCase("FIFA.2005-RELOADED")]
        public void should_parse_pc_from_a_pc_only_release_group(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.PC);
            PlatformParser.ParsePlatformString(postTitle).Should().Be("PC");
        }

        // The two releases that reached Switch entries: the parser itself, not just
        // the platform fallback, has to come back with PC.
        [TestCase("Unrailed-RUNE", "RUNE")]
        [TestCase("Moving Out 2-RUNE", "RUNE")]
        public void should_parse_a_pc_only_group_release_as_pc(string postTitle, string group)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.ReleaseGroup.Should().Be(group);
            parsed.Platform.Should().Be(PlatformFamily.PC);
        }

        [Test]
        public void should_use_the_release_group_the_caller_already_parsed()
        {
            PlatformParser.ParsePlatform("Unrailed", "RUNE").Should().Be(PlatformFamily.PC);
            PlatformParser.ParsePlatform("Unrailed", "rune").Should().Be(PlatformFamily.PC);
            PlatformParser.ParsePlatform("Unrailed", "VENOM").Should().Be(PlatformFamily.Unknown);
            PlatformParser.ParsePlatform("Unrailed", null).Should().Be(PlatformFamily.Unknown);
            PlatformParser.ParsePlatformString("Unrailed", "RUNE").Should().Be("PC");
        }

        // An explicit platform in the name always outranks the group, so a group
        // that also puts out console titles is never read as PC.
        [TestCase("Unrailed Nintendo Switch-RUNE", PlatformFamily.NintendoSwitch)]
        [TestCase("Unrailed [NSP]-RUNE", PlatformFamily.NintendoSwitch)]
        [TestCase("Unrailed.Linux-RUNE", PlatformFamily.Linux)]
        [TestCase("Unrailed.MacOS-CODEX", PlatformFamily.Mac)]
        [TestCase("Unrailed PS4-PLAZA", PlatformFamily.SonyPS4)]
        public void should_prefer_an_explicit_platform_tag_to_the_release_group(string postTitle, PlatformFamily expected)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(expected);
        }

        // Groups whose releases are not all PC, or that are ordinary words, stay silent.
        [TestCase("Unrailed-VENOM")]
        [TestCase("Unrailed-LiGHTFORCE")]
        [TestCase("Unrailed-GGn")]
        [TestCase("Unrailed-rG")]
        [TestCase("Sonic-Unleashed")]
        [TestCase("Unrailed-BiGMAC")]
        [TestCase("Unrailed-FitGirl")]
        [TestCase("Unrailed")]
        public void should_not_guess_pc_from_a_group_that_is_not_pc_only(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.Unknown);
            PlatformParser.ParsePlatformString(postTitle).Should().BeNull();
        }

        [Test]
        public void should_read_the_pc_only_groups_from_the_one_scene_group_list()
        {
            foreach (var group in new[] { "PLAZA", "CODEX", "SKIDROW", "CPY", "EMPRESS", "FLT", "RUNE", "TENOKE", "DINOByTES", "GOG" })
            {
                SceneGroups.IsPcExclusive(group).Should().BeTrue(group);
                SceneGroups.HyphenAlternation.Split('|').Should().Contain(group);
            }

            SceneGroups.IsPcExclusive("VENOM").Should().BeFalse();
            SceneGroups.IsPcExclusive(null).Should().BeFalse();
            SceneGroups.HyphenAlternation.Split('|').Should().Contain(new[] { "rG", "Unleashed", "GGn", "BiGMAC" });
        }

        [TestCase("Game Title (2022).xcz", PlatformFamily.NintendoSwitch)]
        [TestCase("Game Title (2022).nsp", PlatformFamily.NintendoSwitch)]
        [TestCase("Mario Kart World.NUP", PlatformFamily.NintendoSwitch2)]
        [TestCase("Game.iso", PlatformFamily.Unknown)]
        [TestCase("Game.exe", PlatformFamily.Unknown)]
        [TestCase("Game", PlatformFamily.Unknown)]
        [TestCase(null, PlatformFamily.Unknown)]
        public void should_name_the_platform_of_a_file_extension(string path, PlatformFamily expected)
        {
            PlatformParser.ParseFileExtensionPlatform(path).Should().Be(expected);
        }

        [TestCase(PlatformFamily.NintendoSwitch, true)]
        [TestCase(PlatformFamily.NintendoSwitch2, true)]
        [TestCase(PlatformFamily.Nintendo3DS, true)]
        [TestCase(PlatformFamily.PC, false)]
        [TestCase(PlatformFamily.PlayStation, false)]
        [TestCase(PlatformFamily.Unknown, false)]
        public void should_know_which_platforms_have_a_file_format_of_their_own(PlatformFamily platform, bool expected)
        {
            PlatformParser.HasConsoleExtensions(platform).Should().Be(expected);
        }

        [TestCase("Kirby and the Forgotten Land [01004D300C5AE000][v0].nsp", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Kirby and the Forgotten Land [01004D300C5AE000][v0].nsz", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game Title (2022).xci", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Mario Kart World [0100ABC000000000][v0].nup", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title (2025).NUP", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game.Title.2015.wux", PlatformFamily.NintendoWiiU, "Wii U")]
        [TestCase("Game Title (2015) [EUR].wud", PlatformFamily.NintendoWiiU, "Wii U")]
        [TestCase("Game Title (2013) [USA].cia", PlatformFamily.Nintendo3DS, "3DS")]
        public void should_parse_platform_from_console_file_extension(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        // Prowlarr normalises the extension separator to whitespace before
        // gamarr ever sees the release, so the dotted form above never occurs on
        // a real grab. This is the live title, verbatim from the API.
        [TestCase("Kirby and the Forgotten Land [01004D300C5AE000][v0] nsp", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Kirby and the Forgotten Land [01004D300C5AE000][v0] NSP", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Kirby and the Forgotten Land [01004D300C5AE000][v0] nsz", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game Title (2022) xci", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Mario Kart World [0100ABC000000000][v0] nup", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Mario Kart World [0100ABC000000000][v0] NUP", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Game Title (2015) [EUR] wud", PlatformFamily.NintendoWiiU, "Wii U")]
        [TestCase("Game Title (2015) [EUR] WUX", PlatformFamily.NintendoWiiU, "Wii U")]
        [TestCase("Game Title (2013) [USA] cia", PlatformFamily.Nintendo3DS, "3DS")]
        public void should_parse_platform_from_whitespace_separated_console_extension(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        [TestCase("Kirby and the Forgotten Land [v0] iso")]
        [TestCase("Game Title (2011) [EUR][MULTi5] iso")]
        [TestCase("Game Title (2023) [sakura] rar")]
        [TestCase("Game Title (2023) (Base Game) rar")]
        public void should_not_infer_platform_from_whitespace_separated_ambiguous_extension(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.Unknown);
            PlatformParser.ParsePlatformString(postTitle).Should().BeNull();
        }

        [Test]
        public void should_parse_whitespace_separated_console_extension_from_full_parser()
        {
            var result = Parser.Parser.ParseGameTitle("Kirby and the Forgotten Land [01004D300C5AE000][v0] nsp", false);

            result.Should().NotBeNull();
            result.Platform.Should().Be(PlatformFamily.NintendoSwitch);
            result.PlatformString.Should().Be("Switch");
        }

        // The title id alone is a platform marker (#222 sweep: 85 real names carried
        // nothing else): 01 is a Switch application, 04 a native Switch 2 one.
        // These are verbatim from the owner's Prowlarr.
        [TestCase("Hauntii [0100BB801B79C000]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Super Puzzle Pack 2 [01000610199C0000]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Kirby and the Forgotten Land [01004D300C5AE000][v0][Base]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Kirby and the Forgotten Land [01004D300C5AE800][v65536][1.1.0][UPD]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Persona 3 Reload [040091c0232ee000][v262144]", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("FINAL FANTASY VII REMAKE INTERGRADE [040093D0233B0000]", PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Hauntii (0100BB801B79C000)", PlatformFamily.NintendoSwitch, "Switch")]
        public void should_parse_platform_from_switch_title_id(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        // A 16-hex run is only a title id when it starts 01 or 04, and a
        // PlayStation or Xbox tag in the same name still wins.
        [TestCase("Game Title [0A0B0C0D0E0F1011]")]
        [TestCase("Game Title [01004D300C5AE00]")]
        [TestCase("Game Title 01004D300C5AE000")]
        public void should_not_parse_platform_from_something_that_is_not_a_title_id(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.Unknown);
            PlatformParser.ParsePlatformString(postTitle).Should().BeNull();
        }

        [Test]
        public void should_parse_switch_title_id_only_name_from_full_parser()
        {
            var result = Parser.Parser.ParseGameTitle("Hauntii [0100BB801B79C000]", false);

            result.Should().NotBeNull();
            result.PrimaryGameTitle.Should().Be("Hauntii");
            result.Platform.Should().Be(PlatformFamily.NintendoSwitch);
            result.PlatformString.Should().Be("Switch");
        }

        [TestCase("Game Title (2011) [PS3][EUR] nsp", PlatformFamily.SonyPS3, "PS3")]
        [TestCase("Game Title (2011) [PS3][EUR].iso", PlatformFamily.SonyPS3, "PS3")]
        [TestCase("Game Title (2023) [Nintendo Switch].xci", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game Title (2015) Wii U EUR.wud", PlatformFamily.NintendoWiiU, "Wii U")]
        public void should_prefer_platform_token_in_title_over_file_extension(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        [TestCase("Game Title (2011) [EUR][MULTi5].iso")]
        [TestCase("Game.Title.2023.FitGirl.Repack.rar")]
        [TestCase("Game Title (2023) CODEX.bin")]
        public void should_not_infer_platform_from_ambiguous_extension(string postTitle)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(PlatformFamily.Unknown);
            resultString.Should().BeNull();
        }

        [TestCase("Kirby and the Forgotten Land (2022).nsp")]
        [TestCase("Kirby and the Forgotten Land (2022) [v0].nsp")]
        [TestCase("Kirby.and.the.Forgotten.Land.2022.nsp")]
        public void should_parse_console_extension_platform_from_full_parser(string postTitle)
        {
            var result = Parser.Parser.ParseGameTitle(postTitle, false);

            result.Should().NotBeNull();
            result.Platform.Should().Be(PlatformFamily.NintendoSwitch);
            result.PlatformString.Should().Be("Switch");
        }

        // A .nup is the Switch 2 package container (#278), so it must place a
        // release on Switch 2 the way .nsp places one on Switch.
        [TestCase("Mario Kart World (2025).nup")]
        [TestCase("Mario.Kart.World.2025.nup")]
        [TestCase("Mario Kart World [0100ABC000000000][v0] nup")]
        public void should_parse_nup_extension_as_switch_2_from_full_parser(string postTitle)
        {
            var result = Parser.Parser.ParseGameTitle(postTitle, false);

            result.Should().NotBeNull();
            result.Platform.Should().Be(PlatformFamily.NintendoSwitch2);
            result.PlatformString.Should().Be("Switch 2");
        }

        [TestCase("Portal 2 (2011) [Ps3][EUR FREE][MULTi5]")]
        public void should_parse_platform_from_full_parser(string postTitle)
        {
            var result = Parser.Parser.ParseGameTitle(postTitle, true);

            result.Should().NotBeNull();
            result.Platform.Should().Be(PlatformFamily.SonyPS3);
            result.PlatformString.Should().Be("PS3");
        }

        // SuperXCi glues its container token onto the group name with no
        // separator ("...SuperXCi CLC"), so \bXCI\b in SwitchContainerRegex
        // never fires: there is no word boundary between "Super" and "XCi".
        // These are live titles for a real game (Pokemon Let's Go Pikachu)
        // that were staying Unknown before SwitchReleaseGroupRegex was added.
        [TestCase("Pokemon Lets Go Pikachu v1 0 1 SuperXCi CLC", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Pokemon Lets Go Pikachu v1 0 2 EUR SuperXCi CLC", PlatformFamily.NintendoSwitch, "Switch")]
        public void should_parse_switch_platform_from_known_release_group(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(expectedFamily);
            resultString.Should().Be(expectedString);
        }

        // The release-group allowlist is a literal match, not a substring
        // scan: "SuperXCi" glued into a longer word (no word boundary after
        // "XCi") must not trip it, the same way "NSW" deliberately does not
        // match inside "New South Wales" elsewhere in this parser.
        [TestCase("Game Title 2023 SuperXCity Repack")]
        [TestCase("Game Title 2023 MegaSuperXCiWorks")]
        public void should_not_match_release_group_allowlist_inside_another_word(string postTitle)
        {
            var result = PlatformParser.ParsePlatform(postTitle);
            var resultString = PlatformParser.ParsePlatformString(postTitle);

            result.Should().Be(PlatformFamily.Unknown);
            resultString.Should().BeNull();
        }

        // A port note names the platform the game was ported FROM. The release is
        // for the one named outside it.
        [TestCase("Forza Horizon FULL RUS v0 3 0 (homebrew port XBOX 360) for Nintendo Switch [NSP]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Call of Duty Modern Warfare 2 FULL RUS (homebrew XBOX 360 port) for Nintendo Switch [NSP]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Mewgenics (port from NSW2  Ounce2NX) for Nintendo Switch [NSP]", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Dishonored (homebrew port) for Nintendo Switch [NSP]", PlatformFamily.NintendoSwitch, "Switch")]
        public void should_read_the_target_of_a_port_and_not_its_source(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(expectedFamily);
            PlatformParser.ParsePlatformString(postTitle).Should().Be(expectedString);
        }

        // When nothing else in the name says what it is for, the port note is the
        // only evidence there is: "Switch port" is a port TO Switch.
        [TestCase("Two Happy Geese Demo (Switch port)", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Angry Birds Trilogy (Switch port)", PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Game Title (PS3 port)", PlatformFamily.SonyPS3, "PS3")]
        public void should_keep_the_platform_of_a_port_note_when_nothing_else_names_one(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(expectedFamily);
            PlatformParser.ParsePlatformString(postTitle).Should().Be(expectedString);
        }

        // "Switch" is a word and NSW is New South Wales: on their own they named a
        // console for about 320 of the 883 non-game names in the sweep of real
        // release names. These are verbatim, and none of them carries a second marker.
        [TestCase("Time Switch S01E03 MULTI 1080p WEB H264-HiggsBoson")]
        [TestCase("Dateline NBC 2021 10 08 Kill Switch 1080p HEVC x265-MeGusta")]
        [TestCase("Tonight 2023 01 19 Your Car Time to Switch XviD-AFG")]
        [TestCase("Circle Switch")]
        [TestCase("NRL 2019 State Of Origin Game 3 NSW vs QLD UNCUT HDTV x264-PLU")]
        [TestCase("NRLW.2025.State.Of.Origin.Game.1.QLD.Vs.NSW.1080p.HDTV.H264-DARKSPORT")]
        [TestCase("Escape from the City S01E21 Orange NSW The Hatchs XviD-AFG")]
        [TestCase("Selling Houses Australia - S09E05 -Stroud-NSW")]
        [TestCase("Travel Guides S08E10 Country NSW 1080p HDTV x264-NGP")]
        [TestCase("Paper.Mario.The.Origami.King.v1.01.NSW.for.PC.REPACK-KaOs")]
        [TestCase("Pikmin 4 (v1 0 1 Switch Emulators  MULTi11) [FitGirl Repack]")]
        [TestCase("Super Mario Bros. Wonder [v 1.0.0 + эмуляторы Switch] (2023) PC | RePack-FitGirl")]
        [TestCase("満員バスで巨乳が押し付けられ、勃起したチ○ポがスカートをめくり上げてくる SW-274 (SWITCH) 2014 WEB-DL 1080p")]
        public void should_not_read_a_bare_switch_or_nsw_as_the_platform(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.Unknown);
            PlatformParser.ParsePlatformString(postTitle).Should().BeNull();
        }

        // ...but each is enough beside a second marker: the NSW tail of a scene name
        // (NSW and then nothing but metadata), the platform in brackets, or a phrase
        // that names it as the target.
        [TestCase("Splatoon.2.USA.NSW-BigBlueBox")]
        [TestCase("Quest Hunter NSW TRB")]
        [TestCase("Tales of Autumn REPACK NSW TRB")]
        [TestCase("Super.Mario.Odyssey.NSW-BigBlueBox PROPER")]
        [TestCase("Splatoon 2 EUR NSW BigBlueBox")]
        [TestCase("3DMGAME-Splatoon.2.EUR.NSW")]
        [TestCase("Mario_Kart_8_Deluxe_v002_NSW-HR.xci")]
        [TestCase("[NSW] Oreimo 2 - Especiales")]
        [TestCase("SMURFS KART (SWITCH)")]
        [TestCase("Pokémon Legends: Arceus [Switch]")]
        [TestCase("Memories Off Collection for Switch")]
        [TestCase("Angry Birds Trilogy Switch port")]
        public void should_read_a_switch_marker_that_is_corroborated_as_the_platform(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.NintendoSwitch);
            PlatformParser.ParsePlatformString(postTitle).Should().Be("Switch");
        }

        // "Nintendo" corroborates a bare "Switch" unless it is another Nintendo
        // platform's name, and a name for another console says that console.
        [TestCase("Mighty Switch Force! - Nintendo 3DS", PlatformFamily.Nintendo3DS, "3DS")]
        [TestCase("Kill.Switch - Game Boy Advance", PlatformFamily.NintendoGBA, "GBA")]
        public void should_not_let_a_switch_word_hide_the_platform_a_name_gives(string postTitle, PlatformFamily expectedFamily, string expectedString)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(expectedFamily);
            PlatformParser.ParsePlatformString(postTitle).Should().Be(expectedString);
        }

        // A download size is not a Game Boy: "7.6-GB" is hyphenated as often as it is
        // spaced, and the Switch word that used to hide it is no longer there.
        [TestCase("Red Dead Redemption v1 0 40 57107 Bonus Content MULTi13 FitGirl Repack Selective Download from 5.4-GB")]
        [TestCase("Game Title MULTi13 FitGirl Repack Selective Download from 39.3-GB")]
        public void should_not_read_a_hyphenated_download_size_as_a_game_boy(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.Unknown);
            PlatformParser.ParsePlatformString(postTitle).Should().BeNull();
        }

        // A tracker's platform field is the platform, bare word or not.
        [TestCase("Switch", PlatformFamily.NintendoSwitch)]
        [TestCase("NSW", PlatformFamily.NintendoSwitch)]
        [TestCase("Nintendo Switch", PlatformFamily.NintendoSwitch)]
        [TestCase("Switch 2", PlatformFamily.NintendoSwitch2)]
        [TestCase("PS4", PlatformFamily.SonyPS4)]
        [TestCase("PS5", PlatformFamily.SonyPS5)]
        [TestCase("Kill Switch Now", PlatformFamily.Unknown)]
        public void should_parse_a_platform_field(string platformName, PlatformFamily expected)
        {
            PlatformParser.ParsePlatformName(platformName).Should().Be(expected);
        }
    }
}
