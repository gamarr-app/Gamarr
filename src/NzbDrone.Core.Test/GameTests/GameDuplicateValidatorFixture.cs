using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.GameTests
{
    [TestFixture]
    public class GameDuplicateValidatorFixture : CoreTest<GameDuplicateValidator>
    {
        private static Game GivenGame(int id, int igdbId, int steamAppId, PlatformFamily platform, string title = "Zelda Ocarina of Time", int year = 2026, int rawgId = 0)
        {
            return new Game
            {
                Id = id,
                Platform = platform,
                GameMetadata = new GameMetadata
                {
                    IgdbId = igdbId,
                    SteamAppId = steamAppId,
                    RawgId = rawgId,
                    Title = title,
                    CleanTitle = title.CleanGameTitle(),
                    Year = year
                }
            };
        }

        private void GivenLibrary(params Game[] games)
        {
            Mocker.GetMock<IGameService>()
                .Setup(s => s.FindByExternalIds(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
                .Returns((int igdbId, int steamAppId, int rawgId) => new List<Game>(games).FindAll(g => (igdbId > 0 && g.IgdbId == igdbId) || (steamAppId > 0 && g.SteamAppId == steamAppId) || (rawgId > 0 && g.RawgId == rawgId)));

            Mocker.GetMock<IGameService>()
                .Setup(s => s.FindByTitleCandidates(It.IsAny<List<string>>(), out It.Ref<List<string>>.IsAny))
                .Returns(new List<Game>(games));
        }

        [Test]
        public void should_reject_same_platform_duplicate()
        {
            GivenLibrary(GivenGame(1, 405460, 0, PlatformFamily.NintendoSwitch));

            Subject.FindDuplicate(GivenGame(0, 405460, 0, PlatformFamily.NintendoSwitch)).Should().NotBeNull();
        }

        [Test]
        public void should_reject_unknown_platform_add_when_title_exists()
        {
            GivenLibrary(GivenGame(1, 405460, 0, PlatformFamily.NintendoSwitch));

            Subject.FindDuplicate(GivenGame(0, 405460, 0, PlatformFamily.Unknown)).Should().NotBeNull();
        }

        [Test]
        public void should_allow_same_title_on_another_platform()
        {
            GivenLibrary(GivenGame(1, 405460, 0, PlatformFamily.NintendoSwitch));

            Subject.FindDuplicate(GivenGame(0, 405460, 0, PlatformFamily.NintendoN64)).Should().BeNull();
        }

        [TestCase(PlatformFamily.PlayStation, PlatformFamily.SonyPS5)]
        [TestCase(PlatformFamily.PlayStation, PlatformFamily.SonyPS4)]
        [TestCase(PlatformFamily.SonyPS5, PlatformFamily.PlayStation)]
        public void should_not_add_a_second_copy_next_to_a_playstation_ps4_or_ps5_entry(PlatformFamily owned, PlatformFamily added)
        {
            GivenLibrary(GivenGame(1, 405460, 0, owned));

            Subject.FindDuplicate(GivenGame(0, 405460, 0, added)).Should().NotBeNull();
        }

        [Test]
        public void should_allow_a_ps5_copy_next_to_a_ps4_one()
        {
            GivenLibrary(GivenGame(1, 405460, 0, PlatformFamily.SonyPS4));

            Subject.FindDuplicate(GivenGame(0, 405460, 0, PlatformFamily.SonyPS5)).Should().BeNull();
        }

        [Test]
        public void should_allow_platformed_add_next_to_legacy_unknown_entry()
        {
            GivenLibrary(GivenGame(1, 405460, 0, PlatformFamily.Unknown));

            Subject.FindDuplicate(GivenGame(0, 405460, 0, PlatformFamily.PC)).Should().BeNull();
        }

        [Test]
        public void should_reject_steam_add_of_a_game_added_from_igdb()
        {
            GivenLibrary(GivenGame(1, 405460, 0, PlatformFamily.PC));

            Subject.FindDuplicate(GivenGame(0, 0, 12345, PlatformFamily.PC)).Should().NotBeNull();
        }

        [Test]
        public void should_not_match_other_igdb_entry_by_title()
        {
            GivenLibrary(GivenGame(1, 1029, 0, PlatformFamily.PC));

            Subject.FindDuplicate(GivenGame(0, 405460, 0, PlatformFamily.PC)).Should().BeNull();
        }

        [Test]
        public void should_not_match_cross_source_title_with_a_different_year()
        {
            GivenLibrary(GivenGame(1, 405460, 0, PlatformFamily.PC, year: 1998));

            Subject.FindDuplicate(GivenGame(0, 0, 12345, PlatformFamily.PC)).Should().BeNull();
        }

        [Test]
        public void should_reject_same_platform_duplicate_of_a_rawg_only_game()
        {
            GivenLibrary(GivenGame(1, 0, 0, PlatformFamily.PC, rawgId: 777));

            Subject.FindDuplicate(GivenGame(0, 0, 0, PlatformFamily.PC, rawgId: 777)).Should().NotBeNull();
        }

        [Test]
        public void should_allow_a_rawg_only_game_on_another_platform()
        {
            GivenLibrary(GivenGame(1, 0, 0, PlatformFamily.PC, rawgId: 777));

            Subject.FindDuplicate(GivenGame(0, 0, 0, PlatformFamily.PlayStation, rawgId: 777)).Should().BeNull();
        }

        [Test]
        public void should_not_treat_two_games_without_igdb_or_steam_id_as_the_same_game()
        {
            // igdbId 0 and steamAppId 0 mean "unknown", not a shared value
            GivenLibrary(GivenGame(1, 0, 0, PlatformFamily.PC, rawgId: 777));

            Subject.FindDuplicate(GivenGame(0, 0, 0, PlatformFamily.PC, rawgId: 778)).Should().BeNull();
        }

        [Test]
        public void should_not_treat_an_unidentified_game_as_a_duplicate_of_anything()
        {
            GivenLibrary(GivenGame(1, 0, 0, PlatformFamily.PC, rawgId: 777), GivenGame(2, 0, 0, PlatformFamily.PC));

            Subject.FindDuplicate(GivenGame(0, 0, 0, PlatformFamily.PC)).Should().BeNull();
        }

        [Test]
        public void should_not_merge_two_steam_games_that_share_a_rawg_id()
        {
            // RAWG can lump distinct games together; a differing Steam id wins
            GivenLibrary(GivenGame(1, 0, 100, PlatformFamily.PC, rawgId: 777));

            Subject.FindDuplicate(GivenGame(0, 0, 200, PlatformFamily.PC, rawgId: 777)).Should().BeNull();
        }

        [Test]
        public void should_reject_a_steam_add_of_a_game_added_from_rawg_only_with_the_same_rawg_id()
        {
            GivenLibrary(GivenGame(1, 0, 0, PlatformFamily.PC, rawgId: 777));

            Subject.FindDuplicate(GivenGame(0, 0, 200, PlatformFamily.PC, rawgId: 777)).Should().NotBeNull();
        }

        [Test]
        public void should_not_match_itself()
        {
            var game = GivenGame(1, 405460, 0, PlatformFamily.PC);
            GivenLibrary(game);

            Subject.FindDuplicate(game).Should().BeNull();
        }
    }
}
