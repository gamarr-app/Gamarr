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
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    /// <summary>
    /// Releases that list what they come with match their game, and never a
    /// sequel, a spin-off or an add-on as that game (#320).
    /// </summary>
    [TestFixture]
    public class ContentTagMatchFixture : TestBase<ParsingService>
    {
        private const string Yotei = "Ghost of Yotei";
        private const string YoteiComplete = "Ghost of Yotei Complete Edition";

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IReleaseTitleMatcher>(Mocker.Resolve<ReleaseTitleMatcher>());
        }

        private static Game GivenGame(int id, string title)
        {
            return Builder<Game>.CreateNew()
                .With(g => g.Id = id)
                .With(g => g.Title = title)
                .With(g => g.Platform = PlatformFamily.PlayStation)
                .With(g => g.GameMetadata.Value.Title = title)
                .With(g => g.GameMetadata.Value.OriginalTitle = title)
                .With(g => g.GameMetadata.Value.CleanTitle = title.CleanGameTitle())
                .With(g => g.GameMetadata.Value.CleanOriginalTitle = title.CleanGameTitle())
                .With(g => g.GameMetadata.Value.AlternativeTitles = new List<AlternativeTitle>())
                .With(g => g.GameMetadata.Value.Translations = new List<GameTranslation>())
                .With(g => g.GameMetadata.Value.Year = 2025)
                .With(g => g.GameMetadata.Value.SecondaryYear = 0)
                .With(g => g.GameMetadata.Value.Platforms = new List<GamePlatform>())
                .Build();
        }

        // The interactive-search path.
        private Game MapSearched(Game searched, string releaseTitle, params Game[] otherLibraryGames)
        {
            var library = new List<Game> { searched };
            library.AddRange(otherLibraryGames);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetAllGames())
                  .Returns(library);

            return Subject.Map(Parser.Parser.ParseGameTitle(releaseTitle), 0, 0, new GameSearchCriteria { Game = searched }).Game;
        }

        // The RSS path: the library is asked for the release's titles.
        private Game MapFromRss(string releaseTitle, params Game[] library)
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindByTitleCandidates(It.IsAny<List<string>>(), out It.Ref<List<string>>.IsAny))
                  .Returns(library.ToList());

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindByTitle(It.IsAny<List<string>>(), It.IsAny<int?>(), It.IsAny<List<string>>(), It.IsAny<List<Game>>()))
                  .Returns((List<string> titles, int? year, List<string> otherTitles, List<Game> candidates) =>
                      library.FirstOrDefault(g => titles.Any(t => t.CleanGameTitle() == g.GameMetadata.Value.CleanTitle)));

            return Subject.Map(Parser.Parser.ParseGameTitle(releaseTitle), 0, 0, null).Game;
        }

        [TestCase(Yotei, "Ghost.of.Yotei.incl.DLC.PS5-DUPLEX")]
        [TestCase(Yotei, "Ghost.of.Yotei.Complete.Edition.incl.DLC.PS5-DUPLEX")]
        [TestCase(Yotei, "Ghost of Yotei Complete Edition incl DLC + Language Pack PS5 pkg (Updated)")]
        [TestCase("Elden Ring", "Elden.Ring.Incl.DLC-RUNE")]
        [TestCase("Elden Ring", "Elden.Ring.Complete.Edition.incl.All.DLCs-RUNE")]
        [TestCase("Hades", "Hades.Incl.Update.v1.2.PS4-DUPLEX")]
        public void should_match_the_game_of_a_release_that_lists_its_content(string title, string releaseTitle)
        {
            var game = GivenGame(1, title);

            MapSearched(game, releaseTitle).Should().BeSameAs(game);
            MapFromRss(releaseTitle, game).Should().BeSameAs(game);
        }

        [TestCase("Ghost.of.Yotei.Legends.PS5-DUPLEX")]
        [TestCase("Ghost.of.Yotei.Legends.incl.DLC.PS5-DUPLEX")]
        [TestCase("Ghost.of.Yotei.Legends.Complete.Edition.incl.DLC.PS5-DUPLEX")]
        [TestCase("Ghost of Yotei Legends incl DLC + Language Pack PS5 pkg (Updated)")]
        [TestCase("Ghost.of.Yotei.2.incl.DLC.PS5-DUPLEX")]
        public void should_not_match_a_spin_off_or_sequel_to_the_base_game(string releaseTitle)
        {
            var game = GivenGame(1, Yotei);

            MapSearched(game, releaseTitle).Should().BeNull();
            MapFromRss(releaseTitle, game).Should().BeNull();
        }

        [Test]
        public void should_give_a_release_to_the_game_that_is_named_with_the_edition_words()
        {
            var baseGame = GivenGame(1, Yotei);
            var complete = GivenGame(2, YoteiComplete);
            var releaseTitle = "Ghost.of.Yotei.Complete.Edition.incl.DLC.PS5-DUPLEX";

            MapSearched(complete, releaseTitle, baseGame).Should().BeSameAs(complete);
            MapSearched(baseGame, releaseTitle, complete).Should().BeNull();
            MapFromRss(releaseTitle, baseGame, complete).Should().BeSameAs(complete);
        }
    }
}
