using System.Collections.Generic;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Games
{
    // A game found only on RAWG (no Steam page, not on IGDB or IGDB isn't
    // configured) has IgdbId 0 and SteamAppId 0. It is a first-class library
    // entry identified by its RawgId (#296).
    [TestFixture]
    public class AddGameRawgFixture : CoreTest<AddGameService>
    {
        private static Game GivenRawgOnlyGame(int rawgId, PlatformFamily platform = PlatformFamily.Unknown)
        {
            return new Game
            {
                GameMetadata = new GameMetadata
                {
                    RawgId = rawgId,
                    Title = "Rollcage",
                    CleanTitle = "rollcage",
                    SortTitle = "rollcage"
                },
                Platform = platform,
                RootFolderPath = @"C:\games".AsOsAgnostic(),
                QualityProfileId = 1,
                Monitored = true,
                Tags = new HashSet<int>()
            };
        }

        private static GameMetadata GivenRawgMetadata(int rawgId)
        {
            return new GameMetadata
            {
                RawgId = rawgId,
                Title = "Rollcage",
                CleanTitle = "rollcage",
                SortTitle = "rollcage",
                Year = 1999,
                Status = GameStatusType.Released,
                GameType = GameType.MainGame
            };
        }

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IGameSourceLookup>(Mocker.Resolve<GameSourceLookup>());
            Mocker.SetConstant<IAddGamePlatformService>(Mocker.Resolve<AddGamePlatformService>());
            Mocker.SetConstant<IGameMetadataRowAssigner>(Mocker.Resolve<GameMetadataRowAssigner>());

            Mocker.GetMock<IAddGameValidator>()
                  .Setup(s => s.Validate(It.IsAny<Game>()))
                  .Returns(new ValidationResult());

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetGameFolder(It.IsAny<Game>(), It.IsAny<NamingConfig>()))
                  .Returns("Rollcage (1999)");

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.AddGame(It.IsAny<Game>()))
                  .Returns<Game>(g => g);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.AddGames(It.IsAny<List<Game>>()))
                  .Returns<List<Game>>(g => g);

            Mocker.GetMock<IGameMetadataService>()
                  .Setup(s => s.Insert(It.IsAny<GameMetadata>()))
                  .Returns<GameMetadata>(m => m);
        }

        [Test]
        public void should_add_rawg_only_game_through_rawg_not_igdb()
        {
            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(777))
                  .Returns(GivenRawgMetadata(777));

            var result = Subject.AddGame(GivenRawgOnlyGame(777));

            result.RawgId.Should().Be(777);
            result.IgdbId.Should().Be(0);
            result.SteamAppId.Should().Be(0);

            Mocker.GetMock<IProvideGameInfo>()
                  .Verify(v => v.GetGameInfoByRawgId(777), Times.Once());

            Mocker.GetMock<IProvideGameInfo>()
                  .Verify(v => v.GetGameInfoByIgdbId(It.IsAny<int>()), Times.Never());

            Mocker.GetMock<IProvideGameInfo>()
                  .Verify(v => v.GetGameBySteamAppId(It.IsAny<int>()), Times.Never());

            Mocker.GetMock<IGameMetadataService>()
                  .Verify(v => v.Upsert(It.Is<GameMetadata>(m => m.RawgId == 777)), Times.Once());

            Mocker.GetMock<IGameService>()
                  .Verify(v => v.AddGame(It.Is<Game>(g => g.RawgId == 777)), Times.Once());
        }

        [Test]
        public void should_throw_validation_exception_when_rawg_does_not_know_the_game()
        {
            // RAWG down or its key removed: the provider answers null
            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(777))
                  .Returns((GameMetadata)null);

            var ex = Assert.Throws<ValidationException>(() => Subject.AddGame(GivenRawgOnlyGame(777)));

            ex.Errors.Should().Contain(e => e.PropertyName == "RawgId");

            Mocker.GetMock<IGameService>()
                  .Verify(v => v.AddGame(It.IsAny<Game>()), Times.Never());
        }

        [Test]
        public void should_add_two_different_rawg_only_games_in_one_batch()
        {
            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(1))
                  .Returns(GivenRawgMetadata(1));

            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(2))
                  .Returns(GivenRawgMetadata(2));

            Subject.AddGames(new List<Game> { GivenRawgOnlyGame(1), GivenRawgOnlyGame(2) });

            // Both have igdbId 0 and steamAppId 0, which must not read as the
            // same game
            Mocker.GetMock<IGameService>()
                  .Verify(v => v.AddGames(It.Is<List<Game>>(l => l.Count == 2)), Times.Once());

            Mocker.GetMock<IGameMetadataService>()
                  .Verify(v => v.Insert(It.IsAny<GameMetadata>()), Times.Never());
        }

        [Test]
        public void should_reject_the_same_rawg_only_game_twice_for_one_platform_in_a_batch()
        {
            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(1))
                  .Returns(() => GivenRawgMetadata(1));

            Assert.Throws<ValidationException>(() =>
                Subject.AddGames(new List<Game>
                {
                    GivenRawgOnlyGame(1, PlatformFamily.PC),
                    GivenRawgOnlyGame(1, PlatformFamily.PC)
                }));
        }

        [Test]
        public void should_give_the_same_rawg_only_game_on_another_platform_its_own_metadata_row()
        {
            Mocker.GetMock<IProvideGameInfo>()
                  .Setup(s => s.GetGameInfoByRawgId(1))
                  .Returns(() => GivenRawgMetadata(1));

            Subject.AddGames(new List<Game>
            {
                GivenRawgOnlyGame(1, PlatformFamily.PC),
                GivenRawgOnlyGame(1, PlatformFamily.PlayStation)
            });

            Mocker.GetMock<IGameMetadataService>()
                  .Verify(v => v.Insert(It.Is<GameMetadata>(m => m.RawgId == 1)), Times.Once());

            Mocker.GetMock<IGameService>()
                  .Verify(v => v.AddGames(It.Is<List<Game>>(l => l.Count == 2)), Times.Once());
        }
    }
}
