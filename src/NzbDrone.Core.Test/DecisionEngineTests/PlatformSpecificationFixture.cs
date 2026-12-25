using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class PlatformSpecificationFixture : CoreTest<PlatformSpecification>
    {
        private RemoteGame _remoteGame;

        [SetUp]
        public void Setup()
        {
            _remoteGame = new RemoteGame
            {
                ParsedGameInfo = new ParsedGameInfo
                {
                    Platform = PlatformFamily.PC
                },
                Game = new Game
                {
                    QualityProfile = new QualityProfile
                    {
                        PreferredPlatforms = new List<PlatformFamily> { PlatformFamily.PC }
                    }
                }
            };
        }

        [Test]
        public void should_accept_when_no_restrictions()
        {
            _remoteGame.Game.QualityProfile.PreferredPlatforms = null;

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_when_preferred_platforms_empty()
        {
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily>();

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_when_unknown_platform()
        {
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.Unknown;

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_when_matching_platform()
        {
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.PC;
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily>
            {
                PlatformFamily.PC,
                PlatformFamily.PlayStation
            };

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_when_non_matching_platform()
        {
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.Nintendo;
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily>
            {
                PlatformFamily.PC,
                PlatformFamily.PlayStation
            };

            var result = Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation());

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(DownloadRejectionReason.WantedPlatform);
        }

        [TestCase(PlatformFamily.PlayStation, PlatformFamily.SonyPS4, true)]
        [TestCase(PlatformFamily.PlayStation, PlatformFamily.SonyPS5, true)]
        [TestCase(PlatformFamily.SonyPS5, PlatformFamily.PlayStation, true)]
        [TestCase(PlatformFamily.SonyPS3, PlatformFamily.PlayStation, true)]
        [TestCase(PlatformFamily.SonyPS5, PlatformFamily.SonyPS4, false)]
        [TestCase(PlatformFamily.SonyPS4, PlatformFamily.SonyPS5, false)]
        public void should_tell_ps4_from_ps5_for_an_entry(PlatformFamily entry, PlatformFamily release, bool accepted)
        {
            _remoteGame.Game.Platform = entry;
            _remoteGame.ParsedGameInfo.Platform = release;

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().Be(accepted);
        }

        [TestCase(PlatformFamily.SonyPS4)]
        [TestCase(PlatformFamily.SonyPS5)]
        public void should_accept_ps4_and_ps5_for_a_playstation_preference_and_reject_them_without_one(PlatformFamily release)
        {
            _remoteGame.ParsedGameInfo.Platform = release;
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily> { PlatformFamily.PlayStation };

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();

            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily>();

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_accept_broad_nintendo_release_for_specific_nintendo_entry()
        {
            _remoteGame.Game.Platform = PlatformFamily.NintendoDS;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.Nintendo;

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_specific_nintendo_release_for_broad_nintendo_preference()
        {
            _remoteGame.Game.Platform = PlatformFamily.Unknown;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.NintendoGBA;
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily>
            {
                PlatformFamily.Nintendo
            };

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_game_boy_color_release_for_broad_nintendo_preference()
        {
            _remoteGame.Game.Platform = PlatformFamily.Unknown;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.NintendoGBC;
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily>
            {
                PlatformFamily.Nintendo
            };

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_specific_playstation_release_for_broad_playstation_preference()
        {
            _remoteGame.Game.Platform = PlatformFamily.Unknown;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.SonyPSP;
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily>
            {
                PlatformFamily.PlayStation
            };

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        // Pushed releases: a release that names no platform takes the matched entry's, so the
        // pusher does not have to tag the name (the external helper used to append "NSP").
        [Test]
        public void should_accept_an_untagged_pushed_release_for_a_console_entry()
        {
            _remoteGame.Game.Platform = PlatformFamily.NintendoSwitch;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.Unknown;

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation(true, null)).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_an_untagged_release_for_a_console_entry_when_not_pushed()
        {
            _remoteGame.Game.Platform = PlatformFamily.NintendoSwitch;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.Unknown;

            var result = Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation());

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(DownloadRejectionReason.WantedPlatform);
        }

        [Test]
        public void should_still_reject_a_pushed_release_that_names_another_platform()
        {
            _remoteGame.Game.Platform = PlatformFamily.NintendoSwitch;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.PlayStation;

            var result = Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation(true, null));

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(DownloadRejectionReason.WantedPlatform);
        }

        // A release of a PC-only scene group reads as PC (PlatformParser), which a console
        // entry refuses however the release arrived. "Unrailed! NSP" pushed by a helper that
        // appended the tag was the PC release "Unrailed-RUNE".
        [TestCase(false)]
        [TestCase(true)]
        public void should_reject_a_pc_release_for_a_console_entry(bool pushed)
        {
            _remoteGame.Game.Platform = PlatformFamily.NintendoSwitch;
            _remoteGame.ParsedGameInfo = Parser.Parser.ParseGameTitle("Unrailed-RUNE");

            var result = Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation(pushed, null));

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(DownloadRejectionReason.WantedPlatform);
        }

        [TestCase(PlatformFamily.PC)]
        [TestCase(PlatformFamily.Linux)]
        [TestCase(PlatformFamily.Mac)]
        public void should_accept_a_pc_release_for_any_pc_family_entry(PlatformFamily entryPlatform)
        {
            _remoteGame.Game.Platform = entryPlatform;
            _remoteGame.ParsedGameInfo = Parser.Parser.ParseGameTitle("Unrailed-RUNE");

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_a_pc_release_for_a_profile_that_prefers_only_a_console()
        {
            _remoteGame.Game.Platform = PlatformFamily.Unknown;
            _remoteGame.ParsedGameInfo = Parser.Parser.ParseGameTitle("Moving Out 2-RUNE");
            _remoteGame.Game.QualityProfile.PreferredPlatforms = new List<PlatformFamily> { PlatformFamily.NintendoSwitch };

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation()).Accepted.Should().BeFalse();
        }

        // An Unknown entry is platform-agnostic (a multi-platform title stays Unknown on purpose),
        // so being pushed must not give it a platform: the profile's preferences still decide.
        [Test]
        public void should_not_assign_a_platform_to_an_untagged_pushed_release_for_an_agnostic_entry()
        {
            _remoteGame.Game.Platform = PlatformFamily.Unknown;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.Unknown;

            Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation(true, null)).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_still_reject_a_console_tagged_pushed_release_for_an_agnostic_entry_without_a_matching_preference()
        {
            _remoteGame.Game.Platform = PlatformFamily.Unknown;
            _remoteGame.ParsedGameInfo.Platform = PlatformFamily.NintendoSwitch;

            var result = Subject.IsSatisfiedBy(_remoteGame, new ReleaseDecisionInformation(true, null));

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(DownloadRejectionReason.WantedPlatform);
        }
    }
}
