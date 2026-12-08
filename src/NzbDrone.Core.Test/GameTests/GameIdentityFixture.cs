using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.Test.GameTests
{
    [TestFixture]
    public class GameIdentityFixture
    {
        private static GameMetadata Meta(int igdbId = 0, int steamAppId = 0, int rawgId = 0)
        {
            return new GameMetadata { IgdbId = igdbId, SteamAppId = steamAppId, RawgId = rawgId };
        }

        [Test]
        public void should_not_treat_two_unidentified_games_as_the_same()
        {
            GameIdentity.IsSame(Meta(), Meta()).Should().BeFalse();
        }

        [Test]
        public void should_not_match_null()
        {
            GameIdentity.IsSame(Meta(rawgId: 1), null).Should().BeFalse();
            GameIdentity.IsSame(null, Meta(rawgId: 1)).Should().BeFalse();
        }

        [Test]
        public void should_match_on_steam_app_id()
        {
            GameIdentity.IsSame(Meta(steamAppId: 5), Meta(steamAppId: 5, igdbId: 9)).Should().BeTrue();
        }

        [Test]
        public void should_match_on_igdb_id()
        {
            GameIdentity.IsSame(Meta(igdbId: 9), Meta(igdbId: 9)).Should().BeTrue();
        }

        [Test]
        public void should_match_rawg_only_games_on_rawg_id()
        {
            GameIdentity.IsSame(Meta(rawgId: 7), Meta(rawgId: 7)).Should().BeTrue();
            GameIdentity.IsSame(Meta(rawgId: 7), Meta(rawgId: 8)).Should().BeFalse();
        }

        [Test]
        public void should_match_a_rawg_only_game_to_a_steam_game_with_the_same_rawg_id()
        {
            GameIdentity.IsSame(Meta(rawgId: 7), Meta(steamAppId: 5, rawgId: 7)).Should().BeTrue();
        }

        [Test]
        public void should_not_let_rawg_override_a_different_steam_or_igdb_id()
        {
            GameIdentity.IsSame(Meta(steamAppId: 5, rawgId: 7), Meta(steamAppId: 6, rawgId: 7)).Should().BeFalse();
            GameIdentity.IsSame(Meta(igdbId: 5, rawgId: 7), Meta(igdbId: 6, rawgId: 7)).Should().BeFalse();
        }

        [Test]
        public void should_not_match_two_rows_that_each_have_another_id_on_rawg_id_alone()
        {
            GameIdentity.IsSame(Meta(steamAppId: 5, rawgId: 7), Meta(igdbId: 9, rawgId: 7)).Should().BeFalse();
        }

        [Test]
        public void should_only_call_a_game_rawg_only_when_it_has_no_other_id()
        {
            GameIdentity.IsRawgOnly(Meta(rawgId: 7)).Should().BeTrue();
            GameIdentity.IsRawgOnly(Meta(steamAppId: 5, rawgId: 7)).Should().BeFalse();
            GameIdentity.IsRawgOnly(Meta(igdbId: 5, rawgId: 7)).Should().BeFalse();
            GameIdentity.IsRawgOnly(Meta()).Should().BeFalse();
        }

        [Test]
        public void should_have_identity_with_any_one_id()
        {
            GameIdentity.HasIdentity(Meta(rawgId: 7)).Should().BeTrue();
            GameIdentity.HasIdentity(Meta(igdbId: 7)).Should().BeTrue();
            GameIdentity.HasIdentity(Meta(steamAppId: 7)).Should().BeTrue();
            GameIdentity.HasIdentity(Meta()).Should().BeFalse();
            GameIdentity.HasIdentity(null).Should().BeFalse();
        }

        [Test]
        public void should_key_on_the_first_id_present_and_not_at_all_without_one()
        {
            GameIdentity.Key(5, 6, 7).Should().Be("igdb:5");
            GameIdentity.Key(0, 6, 7).Should().Be("steam:6");
            GameIdentity.Key(0, 0, 7).Should().Be("rawg:7");
            GameIdentity.Key(0, 0, 0).Should().BeNull();
        }
    }
}
