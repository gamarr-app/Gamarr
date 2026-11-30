using System;
using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation.Aggregators;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Aggregation.Aggregators
{
    [TestFixture]
    public class AggregateReleaseInfoFixture : CoreTest<AggregateReleaseInfo>
    {
        private LocalGame _localGame;
        private DownloadClientItem _item;

        [SetUp]
        public void Setup()
        {
            _localGame = new LocalGame
            {
                Game = new Game { Id = 5 },
                Path = "/data/Monster Hunter Rise Sunbreak Deluxe Kit.nsp",
                FileGameInfo = new ParsedGameInfo()
            };
            _item = new DownloadClientItem { DownloadId = "abc" };
        }

        private void GivenGrab(string componentId, string title)
        {
            var history = new GameHistory
            {
                EventType = GameHistoryEventType.Grabbed,
                Date = DateTime.UtcNow,
                GameId = 5,
                SourceTitle = title
            };

            if (componentId != null)
            {
                history.Data[GameHistory.COMPONENT_ID] = componentId;
            }

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId("abc"))
                  .Returns(new List<GameHistory> { history });
        }

        private void GivenComponent(int id, GameComponentType type)
        {
            Mocker.GetMock<IGameComponentService>()
                  .Setup(s => s.GetByGame(5))
                  .Returns(new List<GameComponent> { new GameComponent { Id = id, ComponentType = type } });
        }

        [Test]
        public void should_import_a_component_grab_as_that_component_even_when_the_title_says_nothing()
        {
            GivenGrab("9", "Monster Hunter Rise Sunbreak Deluxe Kit");
            GivenComponent(9, GameComponentType.Dlc);

            Subject.Aggregate(_localGame, _item);

            _localGame.ContentType.Should().Be(ReleaseContentType.DlcOnly);
            _localGame.IsComponentRelease.Should().BeTrue();
        }

        [Test]
        public void should_treat_an_update_component_grab_as_an_update()
        {
            GivenGrab("9", "Whatever");
            GivenComponent(9, GameComponentType.Update);

            Subject.Aggregate(_localGame, _item);

            _localGame.ContentType.Should().Be(ReleaseContentType.UpdateOnly);
        }

        [Test]
        public void should_fall_back_to_the_title_when_the_component_is_gone()
        {
            GivenGrab("9", "Game Name [DLC]");
            Mocker.GetMock<IGameComponentService>().Setup(s => s.GetByGame(5)).Returns(new List<GameComponent>());

            Subject.Aggregate(_localGame, _item);

            _localGame.ContentType.Should().Be(ReleaseContentType.DlcOnly);
        }

        [Test]
        public void should_not_mark_a_grab_without_a_component_as_a_component()
        {
            GivenGrab(null, "Monster Hunter Rise (2021) [Switch]");

            Subject.Aggregate(_localGame, _item);

            _localGame.Release.ComponentId.Should().BeNull();
            _localGame.IsComponentRelease.Should().BeFalse();
        }
    }
}
