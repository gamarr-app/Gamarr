using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    /// <summary>
    /// The list of what a release comes with is not part of the game's name, and
    /// an add-on on its own stays an add-on (#320).
    /// </summary>
    [TestFixture]
    public class ContentTagTitleFixture : CoreTest
    {
        [TestCase("Ghost.of.Yotei.incl.DLC.PS5-DUPLEX", "Ghost of Yotei")]
        [TestCase("Ghost of Yotei incl. DLC PS5-DUPLEX", "Ghost of Yotei")]
        [TestCase("Ghost of Yotei includes DLC PS5-DUPLEX", "Ghost of Yotei")]
        [TestCase("Ghost of Yotei including All DLC PS5-DUPLEX", "Ghost of Yotei")]
        [TestCase("Ghost.of.Yotei.All.DLCs.PS5-DUPLEX", "Ghost of Yotei")]
        [TestCase("Ghost of Yotei + 2 DLCs PS5-DUPLEX", "Ghost of Yotei")]
        [TestCase("Ghost.of.Yotei.Complete.Edition.incl.DLC.PS5-DUPLEX", "Ghost of Yotei Complete Edition")]
        [TestCase("Ghost of Yotei Complete Edition incl DLC + Language Pack PS5 pkg (Updated)", "Ghost of Yotei Complete Edition")]
        [TestCase("Elden.Ring.Incl.DLC-RUNE", "Elden Ring")]
        [TestCase("Elden.Ring.Complete.Edition.incl.All.DLCs-RUNE", "Elden Ring Complete Edition")]
        [TestCase("Hades.Incl.Update.v1.2.PS4-DUPLEX", "Hades")]
        public void should_leave_the_list_of_included_content_out_of_the_title(string releaseTitle, string title)
        {
            Parser.Parser.ParseGameTitle(releaseTitle).PrimaryGameTitle.Should().Be(title);
        }

        // Nothing here opens a list of content, so the title is what it was.
        [TestCase("Ghost.of.Yotei.Legends.PS5-DUPLEX", "Ghost of Yotei Legends")]
        [TestCase("Super Mario 3D World + Bowser's Fury", "Super Mario 3D World + Bowser's Fury")]
        [TestCase("Incl.DLC-RUNE", "Incl DLC")]
        public void should_keep_a_title_that_has_no_list_after_it(string releaseTitle, string title)
        {
            Parser.Parser.ParseGameTitle(releaseTitle).PrimaryGameTitle.Should().Be(title);
        }

        [Test]
        public void should_read_everything_but_the_title_from_the_whole_release_name()
        {
            var parsed = Parser.Parser.ParseGameTitle("Ghost.of.Yotei.incl.DLC.PS5-DUPLEX");

            parsed.ReleaseGroup.Should().Be("DUPLEX");
            parsed.Platform.Should().Be(PlatformFamily.SonyPS5);
            parsed.ContentType.Should().Be(ReleaseContentType.BaseGameWithAllDlc);
            parsed.SimpleReleaseTitle.Should().Be("A.Game.incl.DLC.PS5-DUPLEX");
        }

        [Test]
        public void should_read_the_platform_and_content_type_of_a_name_only_its_list_made_unreadable()
        {
            var parsed = Parser.Parser.ParseGameTitle("Ghost of Yotei Complete Edition incl DLC + Language Pack PS5 pkg (Updated)");

            parsed.Platform.Should().Be(PlatformFamily.SonyPS5);
            parsed.ContentType.Should().Be(ReleaseContentType.BaseGameWithAllDlc);
        }

        [TestCase("Ghost.of.Yotei.incl.DLC.PS5-DUPLEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Ghost of Yotei incl. DLC PS5-DUPLEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Ghost of Yotei including DLC PS5-DUPLEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Ghost of Yotei incl 3 DLC PS5-DUPLEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Ghost of Yotei incl DLC + Update v1.2 PS5-DUPLEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Ghost of Yotei Complete Edition + Update v1.2 PS5-DUPLEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Ghost of Yotei incl Update and DLC PS5-DUPLEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Hades.Incl.Update.v1.2.PS4-DUPLEX", ReleaseContentType.Unknown)]
        [TestCase("Game.Name.incl.Update.Only-CODEX", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Name.Update.v2.5.incl.DLC-RUNE", ReleaseContentType.UpdateOnly)]
        public void should_read_a_game_that_comes_with_updates_as_the_game(string releaseTitle, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(releaseTitle).Should().Be(expected);
        }

        [TestCase("Hades.Language.Pack-RUNE")]
        [TestCase("Ghost.of.Yotei.Language.Pack.PS5-DUPLEX")]
        [TestCase("Ghost of Yotei GOTY Language Pack PS5-DUPLEX")]
        [TestCase("Ghost.of.Yotei.Legends.DLC.PS5-DUPLEX")]
        public void should_keep_a_standalone_add_on_an_add_on(string releaseTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(releaseTitle);

            parsed.ContentType.Should().Be(ReleaseContentType.DlcOnly);
            parsed.ContentType.IncludesBaseGame().Should().BeFalse();
        }

        [TestCase("Ghost of Yotei incl Language Pack PS5-DUPLEX")]
        [TestCase("Ghost of Yotei + Language Pack PS5-DUPLEX")]
        [TestCase("Ghost of Yotei with All Language Packs PS5-DUPLEX")]
        [TestCase("Ghost.of.Yotei.Language.Pack.Included.PS5-DUPLEX")]
        public void should_not_read_a_listed_language_pack_as_the_release(string releaseTitle)
        {
            ContentTypeParser.ParseContentType(releaseTitle).IncludesBaseGame().Should().BeTrue();
        }
    }
}
