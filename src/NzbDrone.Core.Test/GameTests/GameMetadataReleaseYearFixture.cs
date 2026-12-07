using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.GameTests
{
    /// <summary>
    /// A release is named after the year of the platform it was made for, which
    /// is not always the year of the game's first release (#294): Marvel's
    /// Spider-Man Remastered is 2020 on PS5 and 2022 on PC.
    /// </summary>
    [TestFixture]
    public class GameMetadataReleaseYearFixture : CoreTest
    {
        private static GameMetadata GivenSpiderMan()
        {
            return new GameMetadata
            {
                Year = 2020,
                Platforms = new List<GamePlatform>
                {
                    new GamePlatform { IgdbId = GamePlatform.CommonPlatforms.PS5, Family = PlatformFamily.PlayStation, ReleaseYear = 2020 },
                    new GamePlatform { IgdbId = GamePlatform.CommonPlatforms.Windows, Family = PlatformFamily.PC, ReleaseYear = 2022 }
                }
            };
        }

        [TestCase(2020)]
        [TestCase(2022)]
        public void should_have_the_year_of_its_first_release_and_of_each_platform(int year)
        {
            GivenSpiderMan().HasReleaseYear(year).Should().BeTrue();
        }

        [TestCase(2019)]
        [TestCase(2021)]
        [TestCase(2023)]
        public void should_not_have_a_year_none_of_its_platforms_came_out_in(int year)
        {
            GivenSpiderMan().HasReleaseYear(year).Should().BeFalse();
        }

        [Test]
        public void should_have_its_secondary_year()
        {
            var game = new GameMetadata { Year = 2019, SecondaryYear = 2021 };

            game.HasReleaseYear(2021).Should().BeTrue();
        }

        // Entries stored before the platform years were recorded have none, and
        // must behave exactly as they did.
        [Test]
        public void should_only_have_its_first_year_when_the_platforms_carry_no_year()
        {
            var game = new GameMetadata
            {
                Year = 2020,
                Platforms = new List<GamePlatform>
                {
                    new GamePlatform { IgdbId = GamePlatform.CommonPlatforms.Windows, Family = PlatformFamily.PC }
                }
            };

            game.HasReleaseYear(2020).Should().BeTrue();
            game.HasReleaseYear(2022).Should().BeFalse();
        }

        [Test]
        public void should_cope_with_a_game_that_has_no_platform_list()
        {
            var game = new GameMetadata { Year = 2020, Platforms = null };

            game.HasReleaseYear(2020).Should().BeTrue();
            game.HasReleaseYear(2022).Should().BeFalse();
        }
    }
}
