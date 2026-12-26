using System.Collections.Generic;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.AlternativeTitles;
using NzbDrone.Core.Games.Translations;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    /// <summary>
    /// Releases named "Title (year) [Platform / Languages / ...]" by a tracker
    /// (#288): tags between the title and the year ended up in the title, a
    /// scene tag stayed in it when the decoration followed, a build hash read as
    /// part of the name, and the game was then rejected for the year of the game
    /// its edition is based on or for a name suffix the release does not repeat.
    /// </summary>
    [TestFixture]
    public class TrackerDecoratedReleaseFixture : TestBase<ParsingService>
    {
        private const string FinalCut = "Disco Elysium: The Final Cut";
        private const string Switch2Edition = "Xenoblade Chronicles 2: Nintendo Switch 2 Edition";

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IReleaseTitleMatcher>(Mocker.Resolve<ReleaseTitleMatcher>());
        }

        private static Game GivenGame(int id, string title, int year, PlatformFamily platform)
        {
            return Builder<Game>.CreateNew()
                .With(g => g.Id = id)
                .With(g => g.Title = title)
                .With(g => g.Platform = platform)
                .With(g => g.GameMetadata.Value.Title = title)
                .With(g => g.GameMetadata.Value.OriginalTitle = title)
                .With(g => g.GameMetadata.Value.CleanTitle = title.CleanGameTitle())
                .With(g => g.GameMetadata.Value.CleanOriginalTitle = title.CleanGameTitle())
                .With(g => g.GameMetadata.Value.AlternativeTitles = new List<AlternativeTitle>())
                .With(g => g.GameMetadata.Value.Translations = new List<GameTranslation>())
                .With(g => g.GameMetadata.Value.Year = year)
                .With(g => g.GameMetadata.Value.SecondaryYear = 0)
                .Build();
        }

        private static ParsedGameInfo Parse(string releaseTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(releaseTitle);

            parsed.Should().NotBeNull("the release name has to parse for the match to be the thing under test");

            return parsed;
        }

        private Game MapSearched(Game searched, string releaseTitle)
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetAllGames())
                  .Returns(new List<Game> { searched });

            return Subject.Map(Parse(releaseTitle), 0, 0, new GameSearchCriteria { Game = searched }).Game;
        }

        // --- Disco Elysium: The Final Cut

        [TestCase("Disco Elysium: The Final Cut (v1.03) (2021) [No-Intro 2021] [Switch / Multi-Language / USA, Europe / ROM]")]
        [TestCase("Disco.Elysium.The.Final.Cut.NSW-MSGA (2021) [Switch / Multi-Language / USA, Europe / ROM]")]
        public void should_match_the_final_cut_switch_release(string releaseTitle)
        {
            var game = GivenGame(1, FinalCut, 2021, PlatformFamily.NintendoSwitch);

            MapSearched(game, releaseTitle).Should().BeSameAs(game);
        }

        // The original game's year, on a release named for the edition.
        [Test]
        public void should_match_an_edition_named_release_carrying_the_original_games_year()
        {
            var game = GivenGame(1, FinalCut, 2021, PlatformFamily.PC);

            MapSearched(game, "Disco.Elysium.The.Final.Cut.v5a8522d9-CODEX (2019) [Windows / Multi-Language / Full ISO]")
                .Should().BeSameAs(game);
        }

        // A later year is not the original game's.
        [Test]
        public void should_not_forgive_a_later_year_on_an_edition_named_release()
        {
            var game = GivenGame(1, FinalCut, 2021, PlatformFamily.PC);

            MapSearched(game, "Disco.Elysium.The.Final.Cut.v5a8522d9-CODEX (2023) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        // Remakes share a plain title with the game they remake: the year is
        // what tells them apart, so an earlier one still rejects.
        [Test]
        public void should_still_reject_an_earlier_year_on_a_plain_title()
        {
            var game = GivenGame(1, "Resident Evil 4", 2023, PlatformFamily.PC);

            MapSearched(game, "Resident.Evil.4-CODEX (2005) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        // The original game, not the Final Cut.
        [Test]
        public void should_not_match_the_original_game_to_the_final_cut()
        {
            var game = GivenGame(1, FinalCut, 2021, PlatformFamily.PC);

            MapSearched(game, "Disco Elysium (2019) [GOG Edition 2019] [Windows / Multi-Language / DRM Free]")
                .Should().BeNull();
        }

        // A bundle is a named product of its own here, as it is for the
        // parenthesised form of the same name, so it is read but not matched.
        [Test]
        public void should_not_match_a_bundle_to_the_final_cut()
        {
            var game = GivenGame(1, FinalCut, 2021, PlatformFamily.PC);

            MapSearched(game, "Disco Elysium: The Final Cut Bundle, GOG Build a0a063ab + Bonus Content [FitGirl Repack] (2019) [GOG Edition 2019] [Windows / Multi-Language / P2P Full Repack]")
                .Should().BeNull();
        }

        // --- Xenoblade Chronicles 2: Nintendo Switch 2 Edition

        [TestCase("Xenoblade Chronicles 2 (NUP) (2026) [Switch 2 / Multi-Language / Region-Free / Home Rip]")]
        [TestCase("Xenoblade_Chronicles_2_(NUP)_(2026)_[Switch_2_/_Multi-Language_/_Region-Free_/_Home_Rip]")]
        public void should_match_a_switch_2_release_without_the_edition_suffix(string releaseTitle)
        {
            var game = GivenGame(1, Switch2Edition, 2026, PlatformFamily.NintendoSwitch2);

            MapSearched(game, releaseTitle).Should().BeSameAs(game);
        }

        [Test]
        public void should_not_match_an_original_switch_release_to_the_switch_2_edition()
        {
            var game = GivenGame(1, Switch2Edition, 2026, PlatformFamily.NintendoSwitch2);

            MapSearched(game, "Xenoblade Chronicles 2 (2017) [Switch / Multi-Language / USA, Europe / ROM]")
                .Should().BeNull();
        }

        [Test]
        public void should_not_match_a_switch_2_sequel_to_the_switch_2_edition()
        {
            var game = GivenGame(1, Switch2Edition, 2026, PlatformFamily.NintendoSwitch2);

            MapSearched(game, "Xenoblade Chronicles 3 (NUP) (2026) [Switch 2 / Multi-Language / Region-Free / Home Rip]")
                .Should().BeNull();
        }

        [Test]
        public void should_keep_the_original_switch_releases_of_the_plain_game()
        {
            var game = GivenGame(1, "Xenoblade Chronicles 2", 2017, PlatformFamily.NintendoSwitch);

            MapSearched(game, "Xenoblade Chronicles 2 (2017) [Switch / Multi-Language / USA, Europe / ROM]")
                .Should().BeSameAs(game);
        }
    }
}
