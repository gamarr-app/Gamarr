using System;
using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.History;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class GrabbedReleaseInfoFixture : CoreTest
    {
        private static GameHistory Grab(int gameId, string title, int minutesAgo = 0)
        {
            return new GameHistory
            {
                EventType = GameHistoryEventType.Grabbed,
                GameId = gameId,
                SourceTitle = title,
                Date = DateTime.UtcNow.AddMinutes(-minutesAgo)
            };
        }

        [Test]
        public void should_name_the_title_of_the_only_grab_for_the_game()
        {
            var release = new GrabbedReleaseInfo(new List<GameHistory> { Grab(7, "Some.Game-GRP (2024) [Windows / English / P2P]") });

            release.GetTitleForGame(7).Should().Be("Some.Game-GRP (2024) [Windows / English / P2P]");
        }

        [Test]
        public void should_name_the_latest_title_when_the_same_game_was_grabbed_twice()
        {
            var release = new GrabbedReleaseInfo(new List<GameHistory>
            {
                Grab(7, "Some.Game-OLD", 30),
                Grab(7, "Some.Game-NEW", 5)
            });

            release.GetTitleForGame(7).Should().Be("Some.Game-NEW");
        }

        [Test]
        public void should_name_no_title_for_another_game()
        {
            var release = new GrabbedReleaseInfo(new List<GameHistory> { Grab(7, "Some.Game-GRP") });

            release.GetTitleForGame(8).Should().BeNull();
        }

        [Test]
        public void should_name_no_title_when_the_download_was_grabbed_for_several_games()
        {
            var release = new GrabbedReleaseInfo(new List<GameHistory>
            {
                Grab(7, "Some.Game.Collection-GRP"),
                Grab(8, "Some.Game.Collection-GRP")
            });

            release.GetTitleForGame(7).Should().BeNull();
            release.GetTitleForGame(8).Should().BeNull();
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void should_name_no_title_for_an_unsaved_game(int gameId)
        {
            var release = new GrabbedReleaseInfo(new List<GameHistory> { Grab(7, "Some.Game-GRP") });

            release.GetTitleForGame(gameId).Should().BeNull();
        }

        [Test]
        public void should_name_no_title_when_the_grab_recorded_none()
        {
            var release = new GrabbedReleaseInfo(new List<GameHistory> { Grab(7, " ") });

            release.GetTitleForGame(7).Should().BeNull();
        }

        [Test]
        public void should_name_no_title_on_a_local_game_without_grab_history()
        {
            var localGame = new LocalGame { Game = new Game { Id = 7 } };

            localGame.GrabTitle.Should().BeNull();
        }
    }
}
