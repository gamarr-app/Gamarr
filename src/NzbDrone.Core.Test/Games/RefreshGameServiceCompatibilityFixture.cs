using System.Collections.Generic;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.AutoTagging;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Commands;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Compatibility;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Games
{
    [TestFixture]
    public class RefreshGameServiceCompatibilityFixture : CoreTest<RefreshGameService>
    {
        private GameMetadata _game;
        private Game _existingGame;

        [SetUp]
        public void Setup()
        {
            _game = Builder<GameMetadata>.CreateNew()
                .With(s => s.Status = GameStatusType.Released)
                .With(s => s.IgdbId = 100)
                .With(s => s.SteamAppId = 1091500)
                .Build();

            _existingGame = Builder<Game>.CreateNew()
                .With(s => s.GameMetadata = _game)
                .With(s => s.Platform = PlatformFamily.Unknown)
                .Build();

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(_existingGame.Id))
                  .Returns(_existingGame);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindGame(_existingGame.Id))
                  .Returns(_existingGame);

            Mocker.GetMock<IGameMetadataService>()
                  .Setup(s => s.Get(_existingGame.GameMetadataId))
                  .Returns(_game);

            var gameInfo = _game.JsonClone();
            gameInfo.CollectionIgdbId = 0;

            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByIgdbId(It.IsAny<int>()))
                  .Returns(gameInfo);

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>(), null))
                  .Returns(string.Empty);

            Mocker.GetMock<IAutoTaggingService>()
                  .Setup(s => s.GetTagChanges(_existingGame))
                  .Returns(new AutoTaggingChanges());
        }

        private void WhenRefreshed()
        {
            Subject.Execute(new RefreshGameCommand(new List<int> { _existingGame.Id }));
        }

        [Test]
        public void should_store_the_ratings_of_a_pc_game()
        {
            var compatibility = new GameCompatibility { SteamDeck = SteamDeckCategory.Verified };

            Mocker.GetMock<IProvideGameCompatibility>()
                  .Setup(s => s.GetCompatibility(1091500, null))
                  .Returns(compatibility);

            WhenRefreshed();

            Mocker.GetMock<IGameMetadataService>()
                  .Verify(v => v.Upsert(It.Is<GameMetadata>(m => m.Compatibility == compatibility)), Times.Once());
        }

        [Test]
        public void should_keep_stored_ratings_when_a_row_is_rebuilt_from_a_metadata_source()
        {
            var stored = new GameMetadata { Id = 5, Compatibility = new GameCompatibility { ProtonDb = ProtonDbTier.Gold } };
            var rebuilt = new GameMetadata();

            rebuilt.UseDbFieldsFrom(stored);

            rebuilt.Compatibility.Should().BeSameAs(stored.Compatibility);
        }

        [TestCase(PlatformFamily.SonyPS5, 1091500)]
        [TestCase(PlatformFamily.NintendoSwitch, 1091500)]
        [TestCase(PlatformFamily.PC, 0)]
        public void should_not_look_up_ratings_without_a_pc_steam_game(PlatformFamily platform, int steamAppId)
        {
            _existingGame.Platform = platform;
            _game.SteamAppId = steamAppId;

            WhenRefreshed();

            Mocker.GetMock<IProvideGameCompatibility>()
                  .Verify(v => v.GetCompatibility(It.IsAny<int>(), It.IsAny<GameCompatibility>()), Times.Never());
        }
    }
}
