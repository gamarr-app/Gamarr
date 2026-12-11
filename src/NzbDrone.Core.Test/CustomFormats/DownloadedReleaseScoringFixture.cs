using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Games;
using NzbDrone.Core.History;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.CustomFormats
{
    // #298: a game was grabbed again and again because the file on disk was scored
    // on the short name the torrent was downloaded under, while every release
    // offered for it was scored on its full indexer title.
    [TestFixture]
    public class DownloadedReleaseScoringFixture : CoreTest<CustomFormatCalculationService>
    {
        private const string P2PTitle = "Metaphor.ReFantazio-voices38 (2024) [Windows / Multi-Language / P2P Release]";
        private const string HomeRipTitle = "Metaphor: ReFantazio (2024) [Windows / Multi-Language / Home Rip]";
        private const string TorrentName = "voices38-metaphor";

        private CustomFormat _pc;
        private CustomFormat _preferredGroups;
        private QualityProfile _profile;
        private Game _game;

        [SetUp]
        public void Setup()
        {
            _pc = new CustomFormat("PC", new ReleaseTitleSpecification { Name = "Windows", Value = "Windows" }) { Id = 1 };
            _preferredGroups = new CustomFormat("Preferred Groups", new ReleaseGroupSpecification { Name = "voices38", Value = "^voices38$" }) { Id = 2 };

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { _pc, _preferredGroups });

            _profile = new QualityProfile
            {
                Name = "Games",
                UpgradeAllowed = true,
                Cutoff = Quality.MultiLang.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                FormatItems = new List<ProfileFormatItem>
                {
                    new ProfileFormatItem { Format = _pc, Score = 1000 },
                    new ProfileFormatItem { Format = _preferredGroups, Score = 1 }
                },
                MinFormatScore = 0,
                MinUpgradeFormatScore = 1,
                CutoffFormatScore = 5000
            };

            _game = new Game { Id = 7, Title = "Metaphor: ReFantazio" };
        }

        private RemoteGame GivenRelease(string title)
        {
            var parsed = Parser.Parser.ParseGameTitle(title);

            parsed.Should().NotBeNull();

            return new RemoteGame
            {
                Game = _game,
                Release = new ReleaseInfo { Title = title },
                ParsedGameInfo = parsed
            };
        }

        private static List<string> Names(List<CustomFormat> formats)
        {
            return formats.Select(f => f.Name).OrderBy(n => n).ToList();
        }

        private static GrabbedReleaseInfo GrabbedAs(int gameId, string title)
        {
            return new GrabbedReleaseInfo(new List<GameHistory>
            {
                new GameHistory { EventType = GameHistoryEventType.Grabbed, GameId = gameId, SourceTitle = title, Date = DateTime.UtcNow }
            });
        }

        // The file as the first download left it: named after the torrent, in a
        // library folder named by the naming format.
        private GameFile GivenImportedFile(string grabTitle)
        {
            return new GameFile
            {
                GameId = _game.Id,
                RelativePath = "Metaphor - ReFantazio (2024)",
                SceneName = TorrentName,
                OriginalFilePath = TorrentName,
                Quality = new QualityModel(Quality.MultiLang),
                Languages = new List<Language>(),
                GrabTitle = grabTitle,
                Size = 1000
            };
        }

        private UpgradeableRejectReason IsUpgradable(List<CustomFormat> current, List<CustomFormat> candidate)
        {
            return Mocker.Resolve<UpgradableSpecification>()
                         .IsUpgradable(_profile, new QualityModel(Quality.MultiLang), current, new QualityModel(Quality.MultiLang), candidate);
        }

        [Test]
        public void should_score_the_imported_file_like_the_release_it_was_grabbed_as()
        {
            var grabbed = Subject.ParseCustomFormat(GivenRelease(P2PTitle), 1000);

            var file = Subject.ParseCustomFormat(GivenImportedFile(P2PTitle), _game);

            grabbed.Should().Contain(_pc);
            Names(file).Should().Equal(Names(grabbed));
        }

        [Test]
        public void should_score_the_file_about_to_be_imported_like_the_release_it_was_grabbed_as()
        {
            var grabbed = Subject.ParseCustomFormat(GivenRelease(P2PTitle), 1000);

            var localGame = new LocalGame
            {
                Game = _game,
                Path = "/downloads/" + TorrentName,
                SceneName = TorrentName,
                Quality = new QualityModel(Quality.MultiLang),
                Languages = new List<Language>(),
                Release = GrabbedAs(_game.Id, P2PTitle)
            };

            Names(Subject.ParseCustomFormat(localGame)).Should().Equal(Names(grabbed));
        }

        [Test]
        public void should_agree_between_the_import_check_and_the_check_on_the_file_it_made()
        {
            var localGame = new LocalGame
            {
                Game = _game,
                Path = "/downloads/" + TorrentName,
                SceneName = TorrentName,
                Quality = new QualityModel(Quality.MultiLang),
                Languages = new List<Language>(),
                Release = GrabbedAs(_game.Id, P2PTitle)
            };

            var file = GivenImportedFile(localGame.GrabTitle);

            Names(Subject.ParseCustomFormat(localGame)).Should().Equal(Names(Subject.ParseCustomFormat(file, _game)));
        }

        [Test]
        public void should_not_grab_the_home_rip_over_the_imported_p2p_release()
        {
            // The sequence from the report: the P2P release was grabbed at
            // PC + Preferred Groups, imported under the torrent's name, and the
            // Home Rip (PC only, +1000) came next.
            var grabbed = Subject.ParseCustomFormat(GivenRelease(P2PTitle), 1000);
            var homeRip = Subject.ParseCustomFormat(GivenRelease(HomeRipTitle), 1000);

            _profile.CalculateCustomFormatScore(grabbed).Should().BeGreaterThanOrEqualTo(1000);
            _profile.CalculateCustomFormatScore(homeRip).Should().Be(1000);

            var imported = Subject.ParseCustomFormat(GivenImportedFile(P2PTitle), _game);

            IsUpgradable(imported, homeRip).Should().Be(UpgradeableRejectReason.CustomFormatScore);
        }

        [Test]
        public void should_keep_scoring_a_file_with_no_grab_title_on_its_own_names()
        {
            // No grab on record (found by a scan, imported by hand, one download
            // for several games): today's reading, which is all there is.
            var legacy = Subject.ParseCustomFormat(GivenImportedFile(null), _game);

            legacy.Should().BeEmpty();

            // ...and the report's loop is what that reading allows.
            var homeRip = Subject.ParseCustomFormat(GivenRelease(HomeRipTitle), 1000);

            IsUpgradable(legacy, homeRip).Should().Be(UpgradeableRejectReason.None);
        }

        [Test]
        public void should_not_read_a_grab_title_the_download_has_for_another_game()
        {
            var localGame = new LocalGame
            {
                Game = _game,
                Path = "/downloads/" + TorrentName,
                SceneName = TorrentName,
                Quality = new QualityModel(Quality.MultiLang),
                Languages = new List<Language>(),
                Release = GrabbedAs(_game.Id + 1, P2PTitle)
            };

            localGame.GrabTitle.Should().BeNull();
            Subject.ParseCustomFormat(localGame).Should().BeEmpty();
        }

        [Test]
        public void should_read_the_release_group_off_the_grab_title_when_the_file_has_none()
        {
            var group = new CustomFormat("KaOs", new ReleaseGroupSpecification { Name = "KaOs", Value = "^KaOs$" }) { Id = 3 };

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { group });

            var file = GivenImportedFile("Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]");
            file.ReleaseGroup = null;

            Subject.ParseCustomFormat(file, _game).Should().Contain(group);
        }

        [Test]
        public void should_keep_the_release_group_the_file_already_has()
        {
            var group = new CustomFormat("KaOs", new ReleaseGroupSpecification { Name = "KaOs", Value = "^KaOs$" }) { Id = 3 };

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { group });

            var file = GivenImportedFile("Assassins.Creed.Unity.v1.5.REPACK2-KaOs (2014) [Windows / English / P2P]");
            file.ReleaseGroup = "ChosenByTheUser";

            Subject.ParseCustomFormat(file, _game).Should().BeEmpty();
        }

        [Test]
        public void should_score_a_dlc_file_on_its_own_grab_title_not_the_bases()
        {
            // A component file carries the title of the release that delivered it,
            // so a DLC imported from a different release is not read as the base.
            var dlc = GivenImportedFile("Metaphor.ReFantazio.Expansion.Pass.DLC-GRP (2024) [Windows / Multi-Language / P2P Release]");
            var baseFile = GivenImportedFile(P2PTitle);

            var dlcFormats = Subject.ParseCustomFormat(dlc, _game);
            var baseFormats = Subject.ParseCustomFormat(baseFile, _game);

            dlcFormats.Should().Contain(_pc);
            dlcFormats.Should().NotContain(_preferredGroups);
            baseFormats.Should().Contain(_pc);
        }
    }
}
