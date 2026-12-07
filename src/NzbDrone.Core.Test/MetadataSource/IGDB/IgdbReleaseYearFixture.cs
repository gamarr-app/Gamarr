using System;
using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.MetadataSource.IGDB.Resource;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.IGDB
{
    /// <summary>
    /// A game's first_release_date is the earliest release on ANY platform, but
    /// a release is named after the year of the platform it was made for:
    /// Marvel's Spider-Man Remastered is 2020 on PS5 and 2022 on PC (#294).
    /// </summary>
    [TestFixture]
    public class IgdbReleaseYearFixture : CoreTest
    {
        private const int Windows = GamePlatform.CommonPlatforms.Windows;
        private const int PS5 = GamePlatform.CommonPlatforms.PS5;
        private const int Switch = GamePlatform.CommonPlatforms.Switch;

        private static long Unix(int year, int month, int day)
        {
            return new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        }

        private static IgdbReleaseDateResource ReleasedOn(int platformId, long? date)
        {
            return new IgdbReleaseDateResource
            {
                Date = date,
                Platform = new IgdbPlatformResource { Id = platformId }
            };
        }

        private static IgdbGameResource GivenSpiderMan()
        {
            return new IgdbGameResource
            {
                ReleaseDates = new List<IgdbReleaseDateResource>
                {
                    ReleasedOn(PS5, Unix(2020, 11, 12)),
                    ReleasedOn(Windows, Unix(2022, 8, 12))
                }
            };
        }

        [Test]
        public void should_read_the_year_a_game_came_out_on_each_platform()
        {
            var game = GivenSpiderMan();

            game.GetReleaseYear(PS5).Should().Be(2020);
            game.GetReleaseYear(Windows).Should().Be(2022);
        }

        [Test]
        public void should_take_the_earliest_release_on_a_platform()
        {
            var game = new IgdbGameResource
            {
                ReleaseDates = new List<IgdbReleaseDateResource>
                {
                    ReleasedOn(Windows, Unix(2023, 3, 1)),
                    ReleasedOn(Windows, Unix(2021, 12, 31)),
                    ReleasedOn(Windows, Unix(2022, 6, 1))
                }
            };

            game.GetReleaseYear(Windows).Should().Be(2021);
        }

        [Test]
        public void should_have_no_year_for_a_platform_the_game_has_no_dated_release_on()
        {
            var game = GivenSpiderMan();

            game.GetReleaseYear(Switch).Should().BeNull();
        }

        // IGDB lists a release with no date for a game that is announced for a
        // platform ("TBD"), and a release the platform of which it has not placed.
        [Test]
        public void should_ignore_a_release_with_no_date_or_no_platform()
        {
            var game = new IgdbGameResource
            {
                ReleaseDates = new List<IgdbReleaseDateResource>
                {
                    ReleasedOn(Windows, null),
                    new IgdbReleaseDateResource { Date = Unix(2019, 5, 5), Platform = null }
                }
            };

            game.GetReleaseYear(Windows).Should().BeNull();
        }

        [Test]
        public void should_have_no_year_when_igdb_returned_no_release_dates()
        {
            new IgdbGameResource().GetReleaseYear(Windows).Should().BeNull();
        }
    }
}
