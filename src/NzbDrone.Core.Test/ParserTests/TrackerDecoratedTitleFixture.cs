using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    /// <summary>
    /// "Title (year) [Platform / Languages / ...]" releases (#288). What sat
    /// between the title and the year, or after the scene tag, stayed in the
    /// parsed title and the release matched no game.
    /// </summary>
    [TestFixture]
    public class TrackerDecoratedTitleFixture : CoreTest
    {
        [TestCase("Xenoblade Chronicles 2 (NUP) (2026) [Switch 2 / Multi-Language / Region-Free / Home Rip]", "Xenoblade Chronicles 2", 2026)]
        [TestCase("Xenoblade_Chronicles_2_(NUP)_(2026)_[Switch_2_/_Multi-Language_/_Region-Free_/_Home_Rip]", "Xenoblade Chronicles 2", 2026)]
        [TestCase("Disco.Elysium.The.Final.Cut.NSW-MSGA (2021) [Switch / Multi-Language / USA, Europe / ROM]", "Disco Elysium The Final Cut", 2021)]
        [TestCase("Disco.Elysium.The.Final.Cut.v5a8522d9-CODEX (2019) [Windows / Multi-Language / Full ISO]", "Disco Elysium The Final Cut", 2019)]
        [TestCase("Disco Elysium: The Final Cut Bundle, GOG Build a0a063ab + Bonus Content [FitGirl Repack] (2019) [GOG Edition 2019] [Windows / Multi-Language / P2P Full Repack]", "Disco Elysium: The Final Cut Bundle", 2019)]
        [TestCase("Disco Elysium (2019) [GOG Edition 2019] [Windows / Multi-Language / DRM Free]", "Disco Elysium", 2019)]
        public void should_read_the_title_and_year_off_a_decorated_release(string postTitle, string title, int year)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.PrimaryGameTitle.Should().Be(title);
            parsed.Year.Should().Be(year);
        }

        // The edition regex may read "Final Cut" out of the title when a year
        // follows it; the matcher puts it back, so the two have to add up.
        [Test]
        public void should_drop_the_version_tag_before_the_year_without_losing_the_name()
        {
            var parsed = Parser.Parser.ParseGameTitle("Disco Elysium: The Final Cut (v1.03) (2021) [No-Intro 2021] [Switch / Multi-Language / USA, Europe / ROM]");

            parsed.Should().NotBeNull();
            parsed.Year.Should().Be(2021);
            $"{parsed.PrimaryGameTitle} {parsed.Edition}".Trim().Should().Be("Disco Elysium: The Final Cut");
        }

        [Test]
        public void should_place_a_nup_release_on_switch_2_and_the_rom_on_switch()
        {
            Parser.Parser.ParseGameTitle("Xenoblade Chronicles 2 (NUP) (2026) [Switch 2 / Multi-Language / Region-Free / Home Rip]")
                .Platform.Should().Be(PlatformFamily.NintendoSwitch2);

            Parser.Parser.ParseGameTitle("Disco.Elysium.The.Final.Cut.NSW-MSGA (2021) [Switch / Multi-Language / USA, Europe / ROM]")
                .Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // A tag with no year after it is the console retry's business, and a
        // date-style version is a version, not a build hash.
        [TestCase("Hades II (v2025.06.18)", "Hades II")]
        public void should_leave_a_version_that_is_not_before_a_year_alone(string postTitle, string title)
        {
            Parser.Parser.ParseGameTitle(postTitle).PrimaryGameTitle.Should().Be(title);
        }

        [TestCase("Disco Elysium The Final Cut vb451f056-Razor1911", "Disco Elysium The Final Cut")]
        public void should_not_keep_a_build_hash_in_the_title(string postTitle, string title)
        {
            Parser.Parser.ParseGameTitle(postTitle).PrimaryGameTitle.Should().Be(title);
        }

        [Test]
        public void should_strip_the_scene_tag_from_a_decorated_name_and_keep_the_decoration()
        {
            ConsoleTitleParser.RemoveRegionMetadata("Disco.Elysium.The.Final.Cut.NSW-MSGA (2021) [Switch / Multi-Language / USA, Europe / ROM]")
                .Should().Be("Disco.Elysium.The.Final.Cut-MSGA (2021) [Switch / Multi-Language / USA, Europe / ROM]");

            ConsoleTitleParser.RemoveRegionMetadata("Pikmin 4 EUR NSW-VENOM (2023) [Switch]")
                .Should().Be("Pikmin 4 (2023) [Switch]");
        }

        // The words of the decoration are not region tags.
        [Test]
        public void should_not_read_regions_out_of_the_decoration()
        {
            ConsoleTitleParser.ParseRegions("Disco.Elysium.The.Final.Cut.NSW-MSGA (2021) [Switch / Multi-Language / USA / EUR]")
                .Should().BeEmpty();
        }

        // NSW as "New South Wales" stays a title word whatever follows it.
        [Test]
        public void should_still_refuse_a_mid_name_nsw_before_a_decoration()
        {
            ConsoleTitleParser.RemoveRegionMetadata("Highway Patrol NSW Australia Simulator (2020) [PC]").Should().BeNull();
        }
    }
}
