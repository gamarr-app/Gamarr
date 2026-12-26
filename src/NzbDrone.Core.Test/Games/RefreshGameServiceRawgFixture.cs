using System.Collections.Generic;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.AutoTagging;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Collections;
using NzbDrone.Core.Games.Commands;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Games
{
    // A game found only on RAWG has IgdbId 0 and SteamAppId 0. Refreshing it
    // goes through RAWG, and when RAWG can't answer (key removed, RAWG down)
    // the game is left exactly as it is: never marked deleted, never blanked.
    [TestFixture]
    public class RefreshGameServiceRawgFixture : CoreTest<RefreshGameService>
    {
        private GameMetadata _game;
        private Game _existingGame;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IGameSourceLookup>(Mocker.Resolve<GameSourceLookup>());

            _game = Builder<GameMetadata>.CreateNew()
                .With(s => s.Status = GameStatusType.Released)
                .With(s => s.IgdbId = 0)
                .With(s => s.SteamAppId = 0)
                .With(s => s.RawgId = 100)
                .With(s => s.Title = "Rollcage")
                .Build();

            _existingGame = Builder<Game>.CreateNew()
                .With(s => s.GameMetadata.Value.Status = GameStatusType.Released)
                .Build();

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(_game.Id))
                  .Returns(_existingGame);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindGame(_game.Id))
                  .Returns(_existingGame);

            Mocker.GetMock<IGameMetadataService>()
                  .Setup(s => s.Get(_game.Id))
                  .Returns(_game);

            Mocker.GetMock<IAddGameCollectionService>()
                  .Setup(v => v.AddGameCollection(It.IsAny<GameCollection>()))
                  .Returns(Builder<GameCollection>.CreateNew().Build());

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>(), null))
                  .Returns(string.Empty);

            Mocker.GetMock<IAutoTaggingService>()
                .Setup(s => s.GetTagChanges(_existingGame))
                .Returns(new AutoTaggingChanges());
        }

        [Test]
        public void should_refresh_a_rawg_only_game_through_rawg()
        {
            var newGameInfo = _game.JsonClone();
            newGameInfo.Title = "Rollcage (refreshed)";

            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(100))
                  .Returns(newGameInfo);

            Subject.Execute(new RefreshGameCommand(new List<int> { _game.Id }));

            Mocker.GetMock<IProvideGameInfo>()
                .Verify(v => v.GetGameInfoByRawgId(100), Times.Once());

            Mocker.GetMock<IProvideGameInfo>()
                .Verify(v => v.GetGameInfoByIgdbId(It.IsAny<int>()), Times.Never());

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.Is<GameMetadata>(s => s.Id == _game.Id && s.RawgId == 100 && s.Title == "Rollcage (refreshed)")), Times.Once());
        }

        [Test]
        public void should_leave_a_rawg_only_game_alone_when_rawg_returns_nothing()
        {
            // RAWG key removed or RAWG down: the aggregate proxy answers null
            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(100))
                  .Returns((GameMetadata)null);

            Subject.Execute(new RefreshGameCommand(new List<int> { _game.Id }));

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.IsAny<GameMetadata>()), Times.Never());

            Mocker.GetMock<IProvideGameInfo>()
                .Verify(v => v.GetGameInfoByIgdbId(It.IsAny<int>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
