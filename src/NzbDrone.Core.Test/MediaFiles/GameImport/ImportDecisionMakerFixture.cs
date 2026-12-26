using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Download;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport
{
    [TestFixture]

    // TODO: Add tests to ensure helpers for augmenters are correctly passed.
    public class ImportDecisionMakerFixture : CoreTest<ImportDecisionMaker>
    {
        private List<string> _videoFiles;
        private LocalGame _localGame;
        private Game _game;
        private QualityModel _quality;
        private ParsedGameInfo _fileInfo;

        private Mock<IImportDecisionEngineSpecification> _pass1;
        private Mock<IImportDecisionEngineSpecification> _pass2;
        private Mock<IImportDecisionEngineSpecification> _pass3;

        private Mock<IImportDecisionEngineSpecification> _fail1;
        private Mock<IImportDecisionEngineSpecification> _fail2;
        private Mock<IImportDecisionEngineSpecification> _fail3;

        [SetUp]
        public void Setup()
        {
            _pass1 = new Mock<IImportDecisionEngineSpecification>();
            _pass2 = new Mock<IImportDecisionEngineSpecification>();
            _pass3 = new Mock<IImportDecisionEngineSpecification>();

            _fail1 = new Mock<IImportDecisionEngineSpecification>();
            _fail2 = new Mock<IImportDecisionEngineSpecification>();
            _fail3 = new Mock<IImportDecisionEngineSpecification>();

            _pass1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());
            _pass2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());
            _pass3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());

            _fail1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail1"));
            _fail2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail2"));
            _fail3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail3"));

            _game = Builder<Game>.CreateNew()
                                     .With(e => e.Path = @"C:\Test\Game".AsOsAgnostic())
                                     .With(e => e.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() })
                                     .Build();

            _quality = new QualityModel(Quality.Scene);

            _localGame = new LocalGame
            {
                Game = _game,
                Quality = _quality,
                Path = @"C:\Test\Unsorted\The.Game.2018.DVDRip.XviD-OSiTV.avi"
            };

            _fileInfo = new ParsedGameInfo
            {
                GameTitles = new List<string> { "The Game" },
                Year = 2018,
                Quality = _quality
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.ParseMinimalPathGameInfo(It.IsAny<string>()))
                .Returns(_fileInfo);

            GivenVideoFiles(new List<string> { @"C:\Test\Unsorted\The.Game.2018.DVDRip.XviD-OSiTV.avi".AsOsAgnostic() });
        }

        private void GivenSpecifications(params Mock<IImportDecisionEngineSpecification>[] mocks)
        {
            Mocker.SetConstant(mocks.Select(c => c.Object));
        }

        private void GivenVideoFiles(IEnumerable<string> videoFiles)
        {
            _videoFiles = videoFiles.ToList();

            Mocker.GetMock<IMediaFileService>()
                  .Setup(c => c.FilterExistingFiles(_videoFiles, It.IsAny<Game>()))
                  .Returns(_videoFiles);
        }

        private void GivenAugmentationSuccess()
        {
            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalGame, DownloadClientItem>((localGame, downloadClientItem) =>
                  {
                      localGame.Game = _localGame.Game;
                  });
        }

        [Test]
        public void should_point_a_folder_shaped_archive_release_at_the_archive_itself()
        {
            // The release that caused this was folder-shaped, so the folder was
            // handed to the decision engine as one opaque unit and everything in
            // it — the archive, a filler .pad dir, scene html, metadata, artwork
            // — was transferred verbatim. Reducing the unit to the archive is
            // what leaves the junk behind.
            var folder = @"C:\Test\Unsorted\Kirby (BlueRoms)".AsOsAgnostic();
            var archive = @"C:\Test\Unsorted\Kirby (BlueRoms)\Kirby.7z".AsOsAgnostic();

            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);
            GivenVideoFiles(new List<string> { folder });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(folder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(folder))
                  .Returns(5700000000);

            Mocker.GetMock<IGameArchiveService>()
                  .Setup(s => s.InspectImportUnit(folder, It.IsAny<bool>()))
                  .Returns(new GameArchiveInspection
                  {
                      ArchivePath = archive,
                      EntryName = "Kirby.xci",
                      EntrySize = 7985954816
                  });

            var decision = Subject.GetImportDecisions(_videoFiles, _game).Single();

            decision.LocalGame.Path.Should().Be(archive);
            decision.LocalGame.ArchiveInspection.Should().NotBeNull();
            decision.LocalGame.ArchiveInspection.EntryName.Should().Be("Kirby.xci");
        }

        [Test]
        public void should_use_the_uncompressed_size_for_an_archive_release()
        {
            // FreeSpaceSpecification, the quality comparison and the upgrade
            // decision all read Size — 5.7 GB in, 7.99 GB out.
            var archive = @"C:\Test\Unsorted\Kirby (BlueRoms)\Kirby.7z".AsOsAgnostic();

            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);
            GivenVideoFiles(new List<string> { archive });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(archive))
                  .Returns(5700000000);

            Mocker.GetMock<IGameArchiveService>()
                  .Setup(s => s.InspectImportUnit(archive, It.IsAny<bool>()))
                  .Returns(new GameArchiveInspection
                  {
                      ArchivePath = archive,
                      EntryName = "Kirby.xci",
                      EntrySize = 7985954816
                  });

            var decision = Subject.GetImportDecisions(_videoFiles, _game).Single();

            decision.LocalGame.Size.Should().Be(7985954816);
        }

        [TestCase(PlatformFamily.Unknown)]
        [TestCase(PlatformFamily.PC)]
        [TestCase(PlatformFamily.Linux)]
        [TestCase(PlatformFamily.Mac)]
        [TestCase(PlatformFamily.PlayStation)]
        [TestCase(PlatformFamily.SonyPS3)]
        [TestCase(PlatformFamily.SonyPS4)]
        [TestCase(PlatformFamily.SonyPS5)]
        [TestCase(PlatformFamily.SonyPSP)]
        [TestCase(PlatformFamily.SonyPSVita)]
        [TestCase(PlatformFamily.Xbox)]
        [TestCase(PlatformFamily.Sega)]
        [TestCase(PlatformFamily.NintendoWii)]
        [TestCase(PlatformFamily.NintendoWiiU)]
        public void should_allow_whole_archive_extraction_where_games_are_sets_of_files(PlatformFamily platform)
        {
            // Unknown is load-bearing: the per-entry platform is optional and
            // most PC entries in a real library never set one, so refusing
            // Unknown would leave the reported bug unfixed.
            var archive = @"C:\Test\Unsorted\Lingo (2021)\Lingo.rar".AsOsAgnostic();

            _game.Platform = platform;

            GivenArchiveRelease(archive);

            Subject.GetImportDecisions(_videoFiles, _game);

            Mocker.GetMock<IGameArchiveService>()
                  .Verify(s => s.InspectImportUnit(archive, true), Times.Once());
        }

        [TestCase(PlatformFamily.NintendoSwitch)]
        [TestCase(PlatformFamily.NintendoSwitch2)]
        [TestCase(PlatformFamily.Nintendo)]
        [TestCase(PlatformFamily.Nintendo3DS)]
        [TestCase(PlatformFamily.NintendoDS)]
        [TestCase(PlatformFamily.NintendoDSi)]
        [TestCase(PlatformFamily.NintendoGBA)]
        [TestCase(PlatformFamily.NintendoGB)]
        [TestCase(PlatformFamily.NintendoGBC)]
        [TestCase(PlatformFamily.NintendoNES)]
        [TestCase(PlatformFamily.NintendoSNES)]
        [TestCase(PlatformFamily.NintendoN64)]
        [TestCase(PlatformFamily.NintendoFDS)]
        [TestCase(PlatformFamily.NintendoVirtualBoy)]
        [TestCase(PlatformFamily.NintendoPokemonMini)]
        [TestCase(PlatformFamily.Atari)]
        [TestCase(PlatformFamily.Mobile)]
        public void should_not_allow_whole_archive_extraction_for_a_cartridge_platform(PlatformFamily platform)
        {
            // A cartridge release can and should be collapsed into one ROM file,
            // so it keeps the original reject-unless-exactly-one rule.
            var archive = @"C:\Test\Unsorted\Kirby (BlueRoms)\Kirby.7z".AsOsAgnostic();

            _game.Platform = platform;

            GivenArchiveRelease(archive);

            Subject.GetImportDecisions(_videoFiles, _game);

            Mocker.GetMock<IGameArchiveService>()
                  .Verify(s => s.InspectImportUnit(archive, false), Times.Once());
        }

        [Test]
        public void should_carry_a_whole_archive_inspection_onto_the_local_game()
        {
            var archive = @"C:\Test\Unsorted\Lingo (2021)\Lingo.rar".AsOsAgnostic();

            _game.Platform = PlatformFamily.Unknown;

            GivenArchiveRelease(archive);

            Mocker.GetMock<IGameArchiveService>()
                  .Setup(s => s.InspectImportUnit(archive, true))
                  .Returns(new GameArchiveInspection
                  {
                      ArchivePath = archive,
                      EntryName = null,
                      EntrySize = 34275328,
                      ExtractWholeArchive = true
                  });

            var decision = Subject.GetImportDecisions(_videoFiles, _game).Single();

            decision.LocalGame.ArchiveInspection.Should().NotBeNull();
            decision.LocalGame.ArchiveInspection.ExtractWholeArchive.Should().BeTrue();
            decision.LocalGame.Path.Should().Be(archive);

            // FreeSpaceSpecification and ImportApprovedGame both read this.
            decision.LocalGame.Size.Should().Be(34275328);
        }

        [Test]
        public void should_carry_a_multi_volume_inspection_onto_the_local_game()
        {
            // The import unit is the set, keyed on its first volume.
            var first = @"C:\Test\Unsorted\Lingo (2021)\Lingo.part01.rar".AsOsAgnostic();
            var second = @"C:\Test\Unsorted\Lingo (2021)\Lingo.part02.rar".AsOsAgnostic();

            _game.Platform = PlatformFamily.PC;

            GivenArchiveRelease(first);

            Mocker.GetMock<IGameArchiveService>()
                  .Setup(s => s.InspectImportUnit(first, true))
                  .Returns(new GameArchiveInspection
                  {
                      ArchivePath = first,
                      Volumes = new List<string> { first, second },
                      EntrySize = 34275328,
                      ExtractWholeArchive = true
                  });

            var decision = Subject.GetImportDecisions(_videoFiles, _game).Single();

            decision.LocalGame.Path.Should().Be(first);
            decision.LocalGame.ArchiveInspection.Volumes.Should().Equal(first, second);
            decision.LocalGame.ArchiveProblem.Should().BeNull();
        }

        [Test]
        public void should_keep_the_archive_problem_for_the_rejection_and_the_path_as_it_was()
        {
            var folder = @"C:\Test\Unsorted\Lingo (2021)".AsOsAgnostic();

            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);
            GivenVideoFiles(new List<string> { folder });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(folder))
                  .Returns(true);

            Mocker.GetMock<IGameArchiveService>()
                  .Setup(s => s.InspectImportUnit(folder, It.IsAny<bool>()))
                  .Throws(new GameArchiveExtractionException("Archive set 'Lingo.part01.rar' is incomplete, missing Lingo.part02.rar"));

            var decision = Subject.GetImportDecisions(_videoFiles, _game).Single();

            decision.LocalGame.ArchiveProblem.Should().Be("Archive set 'Lingo.part01.rar' is incomplete, missing Lingo.part02.rar");
            decision.LocalGame.ArchiveInspection.Should().BeNull();
            decision.LocalGame.Path.Should().Be(folder);

            // Logged, with the file and the reason, for whoever reads the log.
            ExceptionVerification.ExpectedWarns(1);
        }

        private void GivenArchiveRelease(string archive)
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);
            GivenVideoFiles(new List<string> { archive });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(archive))
                  .Returns(32700000);
        }

        [Test]
        public void should_leave_a_normal_release_untouched()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(It.IsAny<string>()))
                  .Returns(1000);

            var decision = Subject.GetImportDecisions(_videoFiles, _game).Single();

            decision.LocalGame.ArchiveInspection.Should().BeNull();
            decision.LocalGame.Path.Should().Be(_videoFiles.Single());
            decision.LocalGame.Size.Should().Be(1000);
        }

        [Test]
        public void should_call_all_specifications()
        {
            var downloadClientItem = Builder<DownloadClientItem>.CreateNew().Build();
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            Subject.GetImportDecisions(_videoFiles, _game, downloadClientItem, null, false, true);

            _fail1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _fail2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _fail3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
        }

        [Test]
        public void should_return_rejected_if_single_specs_fail()
        {
            GivenSpecifications(_fail1);

            var result = Subject.GetImportDecisions(_videoFiles, _game);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_rejected_if_one_of_specs_fail()
        {
            GivenSpecifications(_pass1, _fail1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_videoFiles, _game);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_approved_if_all_specs_pass()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_videoFiles, _game);

            result.Single().Approved.Should().BeTrue();
        }

        [Test]
        public void should_have_same_number_of_rejections_as_specs_that_failed()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            var result = Subject.GetImportDecisions(_videoFiles, _game);
            result.Single().Rejections.Should().HaveCount(3);
        }

        [Test]
        public void should_not_blowup_the_process_due_to_failed_parse()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Throws<TestException>();

            _videoFiles = new List<string>
                {
                    "The.Game.2021.DVDRip.XviD-OSiTV",
                    "The.Game.2021.DVDRip.XviD-OSiTV",
                    "The.Game.2021.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            Subject.GetImportDecisions(_videoFiles, _game);

            Mocker.GetMock<IAggregationService>()
                  .Verify(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()), Times.Exactly(_videoFiles.Count));

            ExceptionVerification.ExpectedErrors(3);
        }

        [Test]
        public void should_call_parsing_service_with_filename_as_simpletitle()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.ParseMinimalPathGameInfo(It.IsAny<string>()))
                .Returns<ParsedGameInfo>(null);

            var folderInfo = new ParsedGameInfo { SimpleReleaseTitle = "A Game Folder 2018", Quality = _quality };

            var result = Subject.GetImportDecisions(_videoFiles, _game, null, folderInfo, true);

            var fileNames = _videoFiles.Select(System.IO.Path.GetFileName);

            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Throws<TestException>();
        }

        [Test]
        public void should_return_a_decision_when_exception_is_caught()
        {
            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Throws<TestException>();

            _videoFiles = new List<string>
                {
                    "The.Game.2021.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            Subject.GetImportDecisions(_videoFiles, _game).Should().HaveCount(1);

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_reject_a_file_removed_before_it_could_be_read_without_logging_an_error()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(It.IsAny<string>()))
                  .Throws(new FileNotFoundException("File doesn't exist"));

            var result = Subject.GetImportDecisions(_videoFiles, _game);

            result.Should().ContainSingle();
            result.Single().Rejections.Should().ContainSingle()
                  .Which.Reason.Should().Be(ImportRejectionReason.FileMissing);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_reject_a_file_the_disk_cannot_read_with_the_reason_and_without_logging_an_error()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(It.IsAny<string>()))
                  .Throws(new System.UnauthorizedAccessException("Access denied"));

            var rejection = Subject.GetImportDecisions(_videoFiles, _game).Single().Rejections.Single();

            rejection.Reason.Should().Be(ImportRejectionReason.FileUnreadable);
            rejection.Message.Should().Contain("Access denied");

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_reject_a_file_a_spec_cannot_read_without_logging_an_error()
        {
            _pass1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Throws(new System.UnauthorizedAccessException("Access denied"));

            GivenSpecifications(_pass1);

            Subject.GetImportDecisions(_videoFiles, _game).Single().Rejections.Single()
                   .Reason.Should().Be(ImportRejectionReason.FileUnreadable);

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
