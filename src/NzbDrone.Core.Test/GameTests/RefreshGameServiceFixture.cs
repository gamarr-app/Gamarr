using System.Collections.Generic;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.AutoTagging;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Collections;
using NzbDrone.Core.Games.Commands;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.GameTests
{
    [TestFixture]
    public class RefreshGameServiceFixture : CoreTest<RefreshGameService>
    {
        private GameMetadata _game;
        private GameCollection _gameCollection;
        private Game _existingGame;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IGameSourceLookup>(Mocker.Resolve<GameSourceLookup>());

            _game = Builder<GameMetadata>.CreateNew()
                .With(s => s.Status = GameStatusType.Released)
                .Build();

            _gameCollection = Builder<GameCollection>.CreateNew()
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
                  .Returns(_gameCollection);

            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByIgdbId(It.IsAny<int>()))
                  .Callback<int>((i) => { throw new GameNotFoundException(i); });

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>(), null))
                  .Returns(string.Empty);

            Mocker.GetMock<IAutoTaggingService>()
                .Setup(s => s.GetTagChanges(_existingGame))
                .Returns(new AutoTaggingChanges());
        }

        private void GivenNewGameInfo(GameMetadata game)
        {
            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByIgdbId(_game.IgdbId))
                  .Returns(game);
        }

        [Test]
        public void should_log_error_if_igdb_id_not_found()
        {
            Subject.Execute(new RefreshGameCommand(new List<int> { _game.Id }));

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.Is<GameMetadata>(s => s.Status == GameStatusType.Deleted)), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_update_if_igdb_id_changed()
        {
            var newGameInfo = _game.JsonClone();
            newGameInfo.IgdbId = _game.IgdbId + 1;

            GivenNewGameInfo(newGameInfo);

            Subject.Execute(new RefreshGameCommand(new List<int> { _game.Id }));

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.Is<GameMetadata>(s => s.IgdbId == newGameInfo.IgdbId)));

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_update_platforms()
        {
            var newGameInfo = _game.JsonClone();
            newGameInfo.Platforms = new List<GamePlatform> { new GamePlatform { Family = PlatformFamily.NintendoSwitch } };

            GivenNewGameInfo(newGameInfo);

            Subject.Execute(new RefreshGameCommand(new List<int> { _game.Id }));

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.Is<GameMetadata>(s => s.Platforms.Count == 1 && s.Platforms[0].Family == PlatformFamily.NintendoSwitch)));
        }

        [Test]
        public void should_mark_as_deleted_if_igdb_id_not_found()
        {
            Subject.Execute(new RefreshGameCommand(new List<int> { _game.Id }));

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.Is<GameMetadata>(s => s.Status == GameStatusType.Deleted)), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_not_remark_as_deleted_if_igdb_id_not_found()
        {
            _game.Status = GameStatusType.Deleted;

            Subject.Execute(new RefreshGameCommand(new List<int> { _game.Id }));

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.IsAny<GameMetadata>()), Times.Never());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_skip_deleted_game_and_still_refresh_the_remaining_games()
        {
            var deletedGameId = _game.Id + 100;

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindGame(deletedGameId))
                  .Returns((Game)null);

            Subject.Execute(new RefreshGameCommand(new List<int> { deletedGameId, _game.Id }));

            Mocker.GetMock<IGameService>()
                  .Verify(v => v.GetGame(deletedGameId), Times.Never());

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.Is<GameMetadata>(s => s.Status == GameStatusType.Deleted)), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_skip_game_deleted_midway_through_the_refresh()
        {
            var deletedGameId = _game.Id + 100;
            var deletedGame = Builder<Game>.CreateNew()
                .With(s => s.Id = deletedGameId)
                .With(s => s.GameMetadata.Value.Status = GameStatusType.Released)
                .Build();

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindGame(deletedGameId))
                  .Returns(deletedGame);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(deletedGameId))
                  .Throws(new ModelNotFoundException(typeof(Game), deletedGameId));

            Subject.Execute(new RefreshGameCommand(new List<int> { deletedGameId, _game.Id }));

            Mocker.GetMock<IGameMetadataService>()
                .Verify(v => v.Upsert(It.Is<GameMetadata>(s => s.Status == GameStatusType.Deleted)), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }
    }
}
