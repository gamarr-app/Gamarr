using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Validation.Paths;

namespace NzbDrone.Core.Test.GameTests
{
    [TestFixture]
    public class GameExistsValidatorFixture : CoreTest<GameExistsValidator>
    {
        private void GivenLibrary(PlatformFamily platform)
        {
            Mocker.GetMock<IGameService>()
                .Setup(s => s.GetAllGames())
                .Returns(new List<Game>
                {
                    new Game
                    {
                        Id = 1,
                        Platform = platform,
                        GameMetadata = new GameMetadata { IgdbId = 405460, SteamAppId = 100, RawgId = 777 }
                    }
                });
        }

        [Test]
        public void should_collide_on_the_same_platform_for_every_external_id()
        {
            GivenLibrary(PlatformFamily.NintendoSwitch);

            Subject.Validate(405460, PlatformFamily.NintendoSwitch).Should().BeFalse();
            Subject.ValidateSteamAppId(100, PlatformFamily.NintendoSwitch).Should().BeFalse();
            Subject.ValidateRawgId(777, PlatformFamily.NintendoSwitch).Should().BeFalse();
        }

        [Test]
        public void should_not_collide_across_platforms_for_any_external_id()
        {
            GivenLibrary(PlatformFamily.NintendoSwitch);

            Subject.Validate(405460, PlatformFamily.PC).Should().BeTrue();
            Subject.ValidateSteamAppId(100, PlatformFamily.PC).Should().BeTrue();
            Subject.ValidateRawgId(777, PlatformFamily.PC).Should().BeTrue();
        }

        [Test]
        public void should_collide_for_an_add_with_no_platform_for_every_external_id()
        {
            GivenLibrary(PlatformFamily.NintendoSwitch);

            Subject.Validate(405460, PlatformFamily.Unknown).Should().BeFalse();
            Subject.ValidateSteamAppId(100, PlatformFamily.Unknown).Should().BeFalse();
            Subject.ValidateRawgId(777, PlatformFamily.Unknown).Should().BeFalse();
        }

        [Test]
        public void should_let_a_platformed_add_through_an_existing_entry_with_no_platform()
        {
            GivenLibrary(PlatformFamily.Unknown);

            Subject.Validate(405460, PlatformFamily.PC).Should().BeTrue();
        }
    }
}
