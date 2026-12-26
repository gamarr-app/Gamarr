using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.RAWG;
using NzbDrone.Core.MetadataSource.RAWG.Resource;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.RAWG
{
    [TestFixture]
    public class RawgGameMapperFixture : CoreTest
    {
        private static RawgGameResource GivenResource(string released = "2017-03-03")
        {
            return new RawgGameResource
            {
                Id = 22511,
                Name = "The Legend of Zelda: Breath of the Wild",
                Released = released,
                Rating = 4.5,
                Ratings_Count = 100,
                Metacritic = 97,
                Background_Image = "https://media.rawg.io/background.jpg",
                Short_Screenshots = new List<RawgScreenshot> { new RawgScreenshot { Image = "https://media.rawg.io/shot.jpg" } },
                Platforms = new List<RawgPlatformWrapper>
                {
                    new RawgPlatformWrapper { Platform = new RawgPlatform { Id = 1, Name = "Nintendo Switch 2", Slug = "nintendo-switch-2" } }
                }
            };
        }

        [Test]
        public void should_map_a_search_hit()
        {
            var game = RawgGameMapper.MapBasic(GivenResource());

            game.Year.Should().Be(2017);
            game.Status.Should().Be(GameStatusType.Released);
            game.PhysicalRelease.Should().Be(new DateTime(2017, 3, 3));
            game.DigitalRelease.Should().BeNull();
            game.Ratings.Igdb.Value.Should().Be(90);
            game.Ratings.Metacritic.Should().BeNull();
            game.Images.Should().ContainSingle(i => i.CoverType == MediaCoverTypes.Fanart);
            game.Platforms.Single().Family.Should().Be(PlatformFamily.NintendoSwitch2);
        }

        [Test]
        public void should_add_the_detail_fields_to_a_full_game()
        {
            var game = RawgGameMapper.Map(GivenResource());

            game.DigitalRelease.Should().Be(game.PhysicalRelease);
            game.AggregatedRating.Should().Be(90);
            game.AggregatedRatingCount.Should().Be(100);
            game.Ratings.Igdb.Votes.Should().Be(100);
            game.Ratings.Metacritic.Value.Should().Be(97);
            game.Images.Select(i => i.CoverType).Should().Equal(MediaCoverTypes.Fanart, MediaCoverTypes.Screenshot);
        }

        [TestCase("2999-01-01", GameStatusType.Announced)]
        [TestCase(null, GameStatusType.Released)]
        public void should_derive_status_from_the_release_date(string released, GameStatusType expected)
        {
            RawgGameMapper.MapBasic(GivenResource(released)).Status.Should().Be(expected);
        }
    }
}
