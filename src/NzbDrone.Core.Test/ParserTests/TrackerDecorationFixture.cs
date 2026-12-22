using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    /// <summary>
    /// A tracker indexer appends "(year) [Platform / Languages / Type]" to the
    /// release name (#294). The title regexes are anchored at the end of the
    /// name, so a release shape that had not been taught about the decoration
    /// fell through to the year shape, which takes everything in front of the
    /// year for the title. The release name is now parsed on its own, the way it
    /// would be parsed without the decoration, and the decoration only supplies
    /// what it states: the year, the platform, the languages.
    /// </summary>
    [TestFixture]
    public class TrackerDecorationFixture : CoreTest
    {
        [TestCase("Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]", "Assassins.Creed.Unity.v1.5.REPACK2-KaOs", 2014, PlatformFamily.PC, "Windows")]
        [TestCase("The Elder Scrolls IV: Oblivion Remastered DE v0.411.140.0 (233194) [FitGirl Repack] (2025) [Windows / Multi-Language / P2P Full Repack]", "The Elder Scrolls IV: Oblivion Remastered DE v0.411.140.0 (233194) [FitGirl Repack]", 2025, PlatformFamily.PC, "Windows")]
        [TestCase("Disco Elysium (2019) [GOG Edition 2019] [Windows / Multi-Language / DRM Free]", "Disco Elysium", 2019, PlatformFamily.PC, "Windows")]
        [TestCase("Monster Hunter Rise: Sunbreak - Deluxe Kit (2021) [Switch / Multi-Language / USA / GameDOX] [DLC]", "Monster Hunter Rise: Sunbreak - Deluxe Kit", 2021, PlatformFamily.NintendoSwitch, "Switch")]
        [TestCase("Xenoblade_Chronicles_2_(NUP)_(2026)_[Switch_2_/_Multi-Language_/_Region-Free_/_Home_Rip]", "Xenoblade_Chronicles_2_(NUP)", 2026, PlatformFamily.NintendoSwitch2, "Switch 2")]
        [TestCase("Some Game [Windows / English / P2P]", "Some Game", 0, PlatformFamily.PC, "Windows")]
        public void should_split_the_decoration_off_the_release_name(string postTitle, string releaseName, int year, PlatformFamily platform, string platformName)
        {
            var decoration = TrackerDecoration.Parse(postTitle);

            decoration.Should().NotBeNull();
            decoration.ReleaseName.Should().Be(releaseName);
            decoration.Year.Should().Be(year);
            decoration.Platform.Should().Be(platform);
            decoration.PlatformName.Should().Be(platformName);
        }

        // A bracket with only a slash in it is not a platform bracket, and a name
        // with no bracket at all has no decoration to cut off.
        [TestCase("Some.Game-GRP (2019) [RUS / ENG]")]
        [TestCase("Some Game (2020) [PC]")]
        [TestCase("Some.Game-GRP (2019)")]
        [TestCase("Some.Game-GRP")]
        [TestCase("[Windows / English] Some Game")]
        [TestCase("")]
        public void should_not_read_a_decoration_out_of_a_name_without_one(string postTitle)
        {
            TrackerDecoration.Parse(postTitle).Should().BeNull();
        }

        [TestCase("Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]", "Assassins Creed Unity", 2014, "KaOs")]
        [TestCase("The.Elder.Scrolls.IV.Oblivion.Remastered.v1.512.105.0.Incl.DLC-GGn (2025) [Windows / Multi-Language / GGn Internal]", "The Elder Scrolls IV Oblivion Remastered", 2025, "GGn")]
        [TestCase("Marvels_Spider-Man_Remastered_v3.618.0.0-Razor1911 (2022) [Windows / Multi-Language / Full ISO]", "Marvels Spider-Man Remastered", 2022, "Razor1911")]
        [TestCase("Marvels.Spider.Man.Remastered.v3.618.MULTi22.REPACK-KaOs (2022) [Windows / Multi-Language / P2P]", "Marvels Spider Man Remastered", 2022, "KaOs")]
        [TestCase("Marvels_Spider-Man_Remastered-FLT (2022) [Windows / Multi-Language / Full ISO]", "Marvels Spider-Man Remastered", 2022, "FLT")]
        [TestCase("ELDEN.RING.Tarnished.Edition-RUNE (2022) [Windows / Multi-Language / Full ISO]", "ELDEN RING Tarnished Edition", 2022, "RUNE")]
        [TestCase("Elden.Ring.v1.17.2.REPACK-KaOs (2022) [Windows / Multi-Language / P2P Full Repack]", "Elden Ring", 2022, "KaOs")]
        [TestCase("ELDEN.RING.NIGHTREIGN.The.Forsaken.Hollows-RUNE (2025) [Windows / Multi-Language / Full ISO]", "ELDEN RING NIGHTREIGN The Forsaken Hollows", 2025, "RUNE")]
        public void should_read_the_release_name_in_front_of_a_tracker_decoration(string postTitle, string title, int year, string group)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.PrimaryGameTitle.Should().Be(title);
            parsed.Year.Should().Be(year);
            parsed.ReleaseGroup.Should().Be(group);
            parsed.Platform.Should().Be(PlatformFamily.PC);
        }

        // The FitGirl name carries its version in front of the parentheses, not
        // in them, and names no group of its own.
        [Test]
        public void should_not_keep_the_version_in_front_of_a_fitgirl_bracket_in_the_title()
        {
            var parsed = Parser.Parser.ParseGameTitle("The Elder Scrolls IV: Oblivion Remastered DE v0.411.140.0 (233194) [FitGirl Repack] (2025) [Windows / Multi-Language / P2P Full Repack]");

            parsed.Should().NotBeNull();
            parsed.PrimaryGameTitle.Should().Be("The Elder Scrolls IV: Oblivion Remastered DE");
            parsed.Year.Should().Be(2025);
            parsed.Platform.Should().Be(PlatformFamily.PC);
        }

        // A repacker's own name for an edition, written as one dotted name with
        // a "+" bundle list after the version, and no year.
        [Test]
        public void should_read_a_bundle_list_after_the_version_as_release_metadata()
        {
            var parsed = Parser.Parser.ParseGameTitle("Elden.Ring.Deluxe.Edition.v1.06+.DLC+.Bonus.Content.+Windows.7.Fix.Repack-FitGirl");

            parsed.Should().NotBeNull();
            parsed.PrimaryGameTitle.Should().Be("Elden Ring Deluxe Edition");
            parsed.ReleaseGroup.Should().Be("FitGirl");
            parsed.Year.Should().Be(0);
            parsed.Platform.Should().Be(PlatformFamily.Unknown, "the name says nothing about its platform, and PC is never guessed");
        }

        [TestCase("Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]", 1, 5, 0, 0)]
        [TestCase("The.Elder.Scrolls.IV.Oblivion.Remastered.v1.512.105.0.Incl.DLC-GGn (2025) [Windows / Multi-Language / GGn Internal]", 1, 512, 105, 0)]
        [TestCase("Marvels_Spider-Man_Remastered_v3.618.0.0-Razor1911 (2022) [Windows / Multi-Language / Full ISO]", 3, 618, 0, 0)]
        [TestCase("Marvels.Spider.Man.Remastered.v3.618.MULTi22.REPACK-KaOs (2022) [Windows / Multi-Language / P2P]", 3, 618, 0, 0)]
        [TestCase("Elden.Ring.v1.17.2.REPACK-KaOs (2022) [Windows / Multi-Language / P2P Full Repack]", 1, 17, 2, 0)]
        [TestCase("Elden.Ring.Deluxe.Edition.v1.06+.DLC+.Bonus.Content.+Windows.7.Fix.Repack-FitGirl", 1, 6, 0, 0)]
        public void should_keep_the_version_of_the_release(string postTitle, int major, int minor, int patch, int build)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameVersion.HasValue.Should().BeTrue();
            parsed.GameVersion.Major.Should().Be(major);
            parsed.GameVersion.Minor.Should().Be(minor);
            parsed.GameVersion.Patch.Should().Be(patch);
            parsed.GameVersion.Build.Should().Be(build);
        }

        [Test]
        public void should_read_the_content_type_off_the_whole_name()
        {
            Parser.Parser.ParseGameTitle("The.Elder.Scrolls.IV.Oblivion.Remastered.v1.512.105.0.Incl.DLC-GGn (2025) [Windows / Multi-Language / GGn Internal]")
                .ContentType.Should().Be(ReleaseContentType.BaseGameWithAllDlc);

            Parser.Parser.ParseGameTitle("Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]")
                .ContentType.Should().Be(ReleaseContentType.Unknown);
        }

        // Custom formats match the release name with the game's own name taken
        // out, and the decoration is part of that name.
        [Test]
        public void should_keep_the_full_release_name_for_custom_formats()
        {
            var postTitle = "Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]";

            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.OriginalTitle.Should().Be(postTitle);
            parsed.ReleaseTitle.Should().Be(postTitle);
            parsed.SimpleReleaseTitle.Should().Be("A.Game.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]");
        }

        [Test]
        public void should_read_the_languages_the_decoration_names()
        {
            Parser.Parser.ParseGameTitle("Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]")
                .Languages.Should().Contain(Language.English);
        }

        // The platform field of the tracker is a statement, so it is used even
        // when the name itself needed the older shapes to read it.
        [Test]
        public void should_place_a_decorated_release_on_the_platform_the_tracker_names()
        {
            Parser.Parser.ParseGameTitle("Cyberpunk 2077 (2020) [Windows / Multi-Language / Full ISO]")
                .Platform.Should().Be(PlatformFamily.PC);

            Parser.Parser.ParseGameTitle("Disco.Elysium.The.Final.Cut.NSW-MSGA (2021) [Switch / Multi-Language / USA, Europe / ROM]")
                .Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // A number at the end of the game's own name is not the year, and the
        // decoration's year must not be overwritten by it.
        [TestCase("Cyberpunk.2077-GOG (2020) [Windows / Multi-Language / DRM Free]", "Cyberpunk 2077", 2020)]
        [TestCase("Cyberpunk 2077 (2020) [Windows / Multi-Language / Full ISO]", "Cyberpunk 2077", 2020)]
        [TestCase("FIFA.2005-RELOADED (2004) [Windows / English / Full ISO]", "FIFA 2005", 2004)]
        [TestCase("FIFA 2005 (2004) [Windows / English / Full ISO]", "FIFA 2005", 2004)]
        [TestCase("Anno.1800-CODEX (2019) [Windows / Multi-Language / Full ISO]", "Anno 1800", 2019)]
        [TestCase("Anno 1800 (2019) [Windows / Multi-Language / Full ISO]", "Anno 1800", 2019)]
        public void should_keep_a_number_in_the_games_own_name_out_of_the_year(string postTitle, string title, int year)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.PrimaryGameTitle.Should().Be(title);
            parsed.Year.Should().Be(year);
        }

        // The platform a PC-only scene group implies is not the name's own tag, so
        // a tracker's explicit field outranks it.
        [Test]
        public void should_let_the_tracker_platform_outrank_the_one_a_scene_group_implies()
        {
            var parsed = Parser.Parser.ParseGameTitle("ELDEN.RING.Tarnished.Edition-RUNE (2022) [Switch / Multi-Language / Full ISO]");

            parsed.Should().NotBeNull();
            parsed.ReleaseGroup.Should().Be("RUNE");
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // The same names without the decoration read exactly as they did.
        [TestCase("Cyberpunk.2077.v2.1-CODEX", "Cyberpunk 2077", 0, "CODEX")]
        [TestCase("FIFA.2005-RELOADED", "FIFA 2005", 0, "RELOADED")]
        [TestCase("Anno.1800.v1.0-CODEX", "Anno 1800", 0, "CODEX")]
        [TestCase("Elden.Ring.v1.17.2-RUNE", "Elden Ring", 0, "RUNE")]
        [TestCase("ELDEN.RING.Tarnished.Edition-RUNE", "ELDEN RING Tarnished Edition", 0, "RUNE")]
        public void should_read_an_undecorated_name_as_it_always_did(string postTitle, string title, int year, string group)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.PrimaryGameTitle.Should().Be(title);
            parsed.Year.Should().Be(year);
            parsed.ReleaseGroup.Should().Be(group);
            parsed.Platform.Should().Be(PlatformFamily.PC, "every one of these groups releases for PC only");
        }
    }
}
