using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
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
    /// Releases named by a tracker for a game that the library knows under a
    /// different year or without the edition the release names (#294).
    ///
    /// A release carries the year of the platform it was made for, so a game
    /// matches any year one of its platforms came out in. An edition is the same
    /// game in a bigger box, so a release that names the game and then an
    /// edition of it matches the game - but over-matching a release is worse
    /// than missing it, so an edition nobody listed only counts when the
    /// release's year says it is this game's, and a name that merely STARTS
    /// with a game's title never does.
    /// </summary>
    [TestFixture]
    public class ReleaseYearAndEditionMatchFixture : TestBase<ParsingService>
    {
        private const string SpiderMan = "Marvel's Spider-Man Remastered";
        private const string Oblivion = "The Elder Scrolls IV: Oblivion Remastered";

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IReleaseTitleMatcher>(Mocker.Resolve<ReleaseTitleMatcher>());
        }

        private static Game GivenGame(int id, string title, int year, params GamePlatform[] platforms)
        {
            return Builder<Game>.CreateNew()
                .With(g => g.Id = id)
                .With(g => g.Title = title)
                .With(g => g.Platform = PlatformFamily.PC)
                .With(g => g.GameMetadata.Value.Title = title)
                .With(g => g.GameMetadata.Value.OriginalTitle = title)
                .With(g => g.GameMetadata.Value.CleanTitle = title.CleanGameTitle())
                .With(g => g.GameMetadata.Value.CleanOriginalTitle = title.CleanGameTitle())
                .With(g => g.GameMetadata.Value.AlternativeTitles = new List<AlternativeTitle>())
                .With(g => g.GameMetadata.Value.Translations = new List<GameTranslation>())
                .With(g => g.GameMetadata.Value.Year = year)
                .With(g => g.GameMetadata.Value.SecondaryYear = 0)
                .With(g => g.GameMetadata.Value.Platforms = platforms.ToList())
                .Build();
        }

        private static GamePlatform OnWindows(int year)
        {
            return new GamePlatform { IgdbId = GamePlatform.CommonPlatforms.Windows, Family = PlatformFamily.PC, ReleaseYear = year };
        }

        private static GamePlatform OnPs5(int year)
        {
            return new GamePlatform { IgdbId = GamePlatform.CommonPlatforms.PS5, Family = PlatformFamily.PlayStation, ReleaseYear = year };
        }

        private static ParsedGameInfo Parse(string releaseTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(releaseTitle);

            parsed.Should().NotBeNull("the release name has to parse for the match to be the thing under test");

            return parsed;
        }

        // The interactive-search path: the release is matched against the game
        // that was searched for.
        private Game MapSearched(Game searched, string releaseTitle, params Game[] otherLibraryGames)
        {
            var library = new List<Game> { searched };
            library.AddRange(otherLibraryGames);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetAllGames())
                  .Returns(library);

            return Subject.Map(Parse(releaseTitle), 0, 0, new GameSearchCriteria { Game = searched }).Game;
        }

        // What GameService.FindByTitle answers for a library of one game: it has
        // to carry that title, and the year, when there is one, has to be one of
        // the game's.
        private static Game FindInLibrary(Game game, List<string> titles, int? year)
        {
            var titleMatches = titles.Any(t => t.CleanGameTitle().ToLowerInvariant() == game.GameMetadata.Value.CleanTitle);
            var yearMatches = !year.HasValue || game.GameMetadata.Value.HasReleaseYear(year.Value);

            return titleMatches && yearMatches ? game : null;
        }

        // The RSS path: there are no search criteria, the library is asked for
        // the release's titles.
        private Game MapFromRss(Game libraryGame, string releaseTitle)
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindByTitleCandidates(It.IsAny<List<string>>(), out It.Ref<List<string>>.IsAny))
                  .Returns(new List<Game> { libraryGame });

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindByTitle(It.IsAny<List<string>>(), It.IsAny<int?>(), It.IsAny<List<string>>(), It.IsAny<List<Game>>()))
                  .Returns((List<string> titles, int? year, List<string> otherTitles, List<Game> candidates) => FindInLibrary(libraryGame, titles, year));

            return Subject.Map(Parse(releaseTitle), 0, 0, null).Game;
        }

        // --- the year of the platform the release was made for

        // IGDB dates the game 2020 (PS5); its PC release is 2022.
        [TestCase("Marvels_Spider-Man_Remastered_v3.618.0.0-Razor1911 (2022) [Windows / Multi-Language / Full ISO]")]
        [TestCase("Marvels.Spider.Man.Remastered.v3.618.MULTi22.REPACK-KaOs (2022) [Windows / Multi-Language / P2P]")]
        [TestCase("Marvels_Spider-Man_Remastered-FLT (2022) [Windows / Multi-Language / Full ISO]")]
        public void should_match_the_year_the_game_came_out_on_the_releases_platform(string releaseTitle)
        {
            var game = GivenGame(1, SpiderMan, 2020, OnPs5(2020), OnWindows(2022));

            MapSearched(game, releaseTitle).Should().BeSameAs(game);
        }

        [Test]
        public void should_still_match_the_year_of_the_games_first_release()
        {
            var game = GivenGame(1, SpiderMan, 2020, OnPs5(2020), OnWindows(2022));

            MapSearched(game, "Marvels_Spider-Man_Remastered-FLT (2020) [PS5 / Multi-Language / Full ISO]")
                .Should().BeSameAs(game);
        }

        // Only a year the game actually came out in is forgiven: a remake that
        // shares a plain title is told apart from the original by its year.
        [Test]
        public void should_not_match_a_year_no_platform_of_the_game_came_out_in()
        {
            var game = GivenGame(1, SpiderMan, 2020, OnPs5(2020), OnWindows(2023));

            MapSearched(game, "Marvels_Spider-Man_Remastered-FLT (2022) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        // A library stored before the platform years were recorded keeps its
        // old behaviour until the next metadata refresh.
        [Test]
        public void should_keep_rejecting_the_platform_year_while_the_game_has_none_recorded()
        {
            var game = GivenGame(1, SpiderMan, 2020);

            MapSearched(game, "Marvels_Spider-Man_Remastered-FLT (2022) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        [Test]
        public void should_match_the_oblivion_release_that_carries_its_games_year()
        {
            var game = GivenGame(1, Oblivion, 2025);

            MapSearched(game, "The.Elder.Scrolls.IV.Oblivion.Remastered.v1.512.105.0.Incl.DLC-GGn (2025) [Windows / Multi-Language / GGn Internal]")
                .Should().BeSameAs(game);
        }

        // "DE" is an abbreviation of an edition, and abbreviations are not
        // read as one: "<Game> DE" is as likely a remake of an older game.
        [Test]
        public void should_not_read_an_abbreviation_after_the_title_as_an_edition()
        {
            var game = GivenGame(1, Oblivion, 2025);

            MapSearched(game, "The Elder Scrolls IV: Oblivion Remastered DE v0.411.140.0 (233194) [FitGirl Repack] (2025) [Windows / Multi-Language / P2P Full Repack]")
                .Should().BeNull();
        }

        // --- an edition of the game

        // "Tarnished Edition" is not in any list. It is Elden Ring because the
        // release says 2022 and Elden Ring came out in 2022.
        [Test]
        public void should_match_an_unlisted_edition_when_the_release_year_is_the_games_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapSearched(game, "ELDEN.RING.Tarnished.Edition-RUNE (2022) [Windows / Multi-Language / Full ISO]")
                .Should().BeSameAs(game);
        }

        [Test]
        public void should_not_match_an_unlisted_edition_without_a_release_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapSearched(game, "ELDEN.RING.Tarnished.Edition-RUNE").Should().BeNull();
        }

        [Test]
        public void should_not_match_an_unlisted_edition_when_the_release_year_is_not_the_games_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapSearched(game, "ELDEN.RING.Tarnished.Edition-RUNE (2025) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        // A listed edition is the same game with or without a year.
        [Test]
        public void should_match_a_listed_edition_without_a_release_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapSearched(game, "Elden.Ring.Deluxe.Edition.v1.06+.DLC+.Bonus.Content.+Windows.7.Fix.Repack-FitGirl")
                .Should().BeSameAs(game);
        }

        [Test]
        public void should_match_a_listed_edition_carrying_the_games_year()
        {
            var game = GivenGame(1, "Hogwarts Legacy", 2023, OnWindows(2023));

            MapSearched(game, "Hogwarts.Legacy.Deluxe.Edition-CODEX (2023) [Windows / Multi-Language / Full ISO]")
                .Should().BeSameAs(game);
        }

        // The year of a release is checked whether or not the edition is listed.
        [Test]
        public void should_not_match_a_listed_edition_carrying_another_year()
        {
            var game = GivenGame(1, "Hogwarts Legacy", 2023, OnWindows(2023));

            MapSearched(game, "Hogwarts.Legacy.Deluxe.Edition-CODEX (2019) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        // --- a different game whose title starts with the searched game's

        // A DLC-sized subtitle after the title is not an edition word at all.
        [Test]
        public void should_not_match_a_different_game_named_after_the_searched_one()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapSearched(game, "ELDEN.RING.NIGHTREIGN.The.Forsaken.Hollows-RUNE (2025) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        [Test]
        public void should_not_match_an_edition_of_a_different_game_named_after_the_searched_one()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapSearched(game, "Elden.Ring.Nightreign.Deluxe.Edition-RUNE (2025) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        // "<Game> Deluxe" is a game of its own in the library: a release named
        // after it belongs to it, not to the shorter title.
        [Test]
        public void should_not_give_an_edition_release_to_the_shorter_title_when_another_game_is_a_closer_match()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));
            var closer = GivenGame(2, "Elden Ring Deluxe", 2022, OnWindows(2022));

            MapSearched(game, "Elden.Ring.Deluxe.Edition-CODEX", closer).Should().BeNull();
        }

        // An update of an edition is an add-on, and the add-on rules decide it.
        [Test]
        public void should_leave_an_update_of_an_edition_to_the_addon_rules()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapSearched(game, "Elden.Ring.Deluxe.Edition.Update.v1.2-CODEX").Should().BeNull();
        }

        // --- the RSS path, which has no searched game

        [Test]
        public void should_find_the_game_of_a_listed_edition_release_by_the_title_less_its_edition()
        {
            var game = GivenGame(1, "Hogwarts Legacy", 2023, OnWindows(2023));

            MapFromRss(game, "Hogwarts Legacy Deluxe Edition EMPRESS").Should().BeSameAs(game);
        }

        [Test]
        public void should_find_the_game_of_an_unlisted_edition_release_by_its_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapFromRss(game, "ELDEN.RING.Tarnished.Edition-RUNE (2022) [Windows / Multi-Language / Full ISO]")
                .Should().BeSameAs(game);
        }

        [Test]
        public void should_look_the_edition_release_up_with_its_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapFromRss(game, "ELDEN.RING.Tarnished.Edition-RUNE (2022) [Windows / Multi-Language / Full ISO]");

            Mocker.GetMock<IGameService>()
                  .Verify(s => s.FindByTitle(It.Is<List<string>>(titles => titles.Contains("ELDEN RING")), 2022, It.IsAny<List<string>>(), It.IsAny<List<Game>>()), Times.Once());
        }

        [Test]
        public void should_not_find_the_game_of_an_unlisted_edition_release_without_a_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapFromRss(game, "ELDEN.RING.Tarnished.Edition-RUNE").Should().BeNull();
        }

        [Test]
        public void should_not_find_the_game_of_an_unlisted_edition_release_by_another_year()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapFromRss(game, "ELDEN.RING.Tarnished.Edition-RUNE (2025) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        [Test]
        public void should_not_find_a_different_game_named_after_the_library_game_by_rss()
        {
            var game = GivenGame(1, "Elden Ring", 2022, OnWindows(2022));

            MapFromRss(game, "ELDEN.RING.NIGHTREIGN.The.Forsaken.Hollows-RUNE (2025) [Windows / Multi-Language / Full ISO]")
                .Should().BeNull();
        }

        [Test]
        public void should_find_the_game_by_the_platform_year_by_rss()
        {
            var game = GivenGame(1, SpiderMan, 2020, OnPs5(2020), OnWindows(2022));

            MapFromRss(game, "Marvels_Spider-Man_Remastered-FLT (2022) [Windows / Multi-Language / Full ISO]")
                .Should().BeSameAs(game);
        }
    }
}
