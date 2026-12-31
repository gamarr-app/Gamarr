using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Exceptions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Games;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation;
using NzbDrone.Core.MediaFiles.GameImport.Manual;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Manual
{
    [TestFixture]
    public class ManualImportServiceFixture : CoreTest<ManualImportService>
    {
        private string _outputPath;
        private TrackedDownload _trackedDownload;

        [SetUp]
        public void Setup()
        {
            _outputPath = @"C:\DropFolder\MyDownload".AsOsAgnostic();

            var downloadItem = Builder<DownloadClientItem>.CreateNew()
                .With(d => d.OutputPath = new OsPath(_outputPath))
                .Build();

            // ImportItem is only populated once CompletedDownloadService has tried to
            // import the download, which doesn't always happen before a manual import runs.
            _trackedDownload = Builder<TrackedDownload>.CreateNew()
                .With(t => t.ImportItem = null)
                .With(t => t.DownloadItem = downloadItem)
                .Build();

            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find(It.IsAny<string>()))
                  .Returns(_trackedDownload);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(It.IsAny<string>()))
                  .Returns(false);
        }

        private void GivenImportResult(string path, Game game, params string[] errors)
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(It.IsAny<int>()))
                  .Returns(game);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(path))
                  .Returns(true);

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Returns<LocalGame, DownloadClientItem>((l, d) => l);

            Mocker.GetMock<IImportApprovedGame>()
                  .Setup(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()))
                  .Returns(new List<ImportResult> { new ImportResult(new ImportDecision(new LocalGame { Path = path, Game = game }), errors) });
        }

        private void GivenFailedImport(string path, Game game, Exception exception)
        {
            GivenImportResult(path, game);

            Mocker.GetMock<IImportApprovedGame>()
                  .Setup(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(new ImportDecision(new LocalGame { Path = path, Game = game }), exception, "Failed to import game", exception.Message)
                  });
        }

        private static IOException ReadOnlyFileSystem()
        {
            // EROFS is errno 30 on Unix; Windows reports ERROR_WRITE_PROTECT (19) as an HRESULT.
            var hResult = OperatingSystem.IsWindows() ? unchecked((int)0x80070013) : 30;

            return new IOException("Read-only file system", hResult);
        }

        private static ManualImportCommand CommandFor(string path)
        {
            return new ManualImportCommand
            {
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = path, GameId = 1, Quality = new QualityModel(Quality.Unknown), Languages = new List<Language> { Language.Unknown } }
                }
            };
        }

        [Test]
        public void should_fail_the_command_when_every_file_fails_to_import()
        {
            var path = @"C:\DropFolder\Game.nup".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };

            GivenImportResult(path, game, "Failed to import game", "boom");

            FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                         .Should().Throw<CommandFailedException>()
                         .WithMessage("*boom*");
        }

        [Test]
        public void should_refuse_a_folder_that_is_still_downloading()
        {
            var path = @"C:\DropFolder\Game".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };

            GivenImportResult(path, game);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(path))
                  .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(path))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(path, true))
                  .Returns(new[] { Path.Combine(path, "setup.exe"), Path.Combine(path, "fg-01.bin.download") });

            FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                         .Should().Throw<ManualImportRefusedException>()
                         .WithMessage("*fg-01.bin.download*");

            Mocker.GetMock<IImportApprovedGame>()
                  .Verify(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_report_a_read_only_file_system_failure()
        {
            var path = @"C:\DropFolder\Game.nup".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };

            GivenFailedImport(path, game, ReadOnlyFileSystem());

            var ex = FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                                  .Should().Throw<CommandFailedException>()
                                  .WithMessage("Manual import failed for 1 file(s): Failed to import game; Read-only file system")
                                  .Which;

            ex.Should().BeAssignableTo<IEnvironmentalException>();
        }

        [Test]
        public void should_not_report_an_existing_destination()
        {
            var path = @"C:\DropFolder\Game.nup".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };

            GivenFailedImport(path, game, new DestinationAlreadyExistsException("Destination already exists."));

            FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                         .Should().Throw<CommandFailedException>()
                         .Which.Should().BeAssignableTo<IEnvironmentalException>();
        }

        [Test]
        public void should_not_report_a_guard_rejection()
        {
            var path = @"C:\DropFolder\Metroid.Prime.4.Beyond.NSW2-GRP.nsp".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Metroid".AsOsAgnostic(), Platform = PlatformFamily.NintendoSwitch };

            GivenImportResult(path, game);

            var ex = FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                                  .Should().Throw<CommandFailedException>()
                                  .Which;

            ex.Should().BeAssignableTo<IEnvironmentalException>();
            ex.InnerException.Should().BeNull();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_keep_the_cause_of_an_unexpected_failure_for_reporting()
        {
            var path = @"C:\DropFolder\Game.nup".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var cause = new InvalidOperationException("boom");

            GivenFailedImport(path, game, cause);

            var ex = FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                                  .Should().Throw<CommandFailedException>()
                                  .WithMessage("Manual import failed for 1 file(s): Failed to import game; boom")
                                  .Which;

            ex.InnerException.Should().BeSameAs(cause);
            ex.Should().NotBeAssignableTo<IEnvironmentalException>();
        }

        [Test]
        public void should_refuse_release_for_another_platform_without_importing()
        {
            var path = @"C:\DropFolder\Metroid.Prime.4.Beyond.NSW2-GRP.nsp".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Metroid".AsOsAgnostic(), Platform = PlatformFamily.NintendoSwitch };

            GivenImportResult(path, game);

            FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                         .Should().Throw<CommandFailedException>()
                         .WithMessage("*platform*");

            Mocker.GetMock<IImportApprovedGame>()
                  .Verify(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [TestCase(PlatformFamily.PC, "Disco.Elysium.The.Final.Cut-GRP.zip")]
        [TestCase(PlatformFamily.SonyPS5, "Ghost.of.Yotei.Complete.Edition.incl.DLC.PS5-DUPLEX.part001.rar")]
        public void should_inspect_archive_before_importing(PlatformFamily platform, string fileName)
        {
            var path = (@"C:\DropFolder\" + fileName).AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Disco".AsOsAgnostic(), Platform = platform };

            GivenImportResult(path, game);

            Mocker.GetMock<IMakeImportDecision>()
                  .Setup(s => s.InspectArchive(It.IsAny<LocalGame>()))
                  .Callback<LocalGame>(l => l.ArchiveInspection = new GameArchiveInspection { ArchivePath = l.Path, ExtractWholeArchive = true });

            Subject.Execute(CommandFor(path));

            Mocker.GetMock<IMakeImportDecision>().Verify(s => s.InspectArchive(It.IsAny<LocalGame>()), Times.Once());
            Mocker.GetMock<IImportApprovedGame>()
                  .Verify(s => s.Import(It.Is<List<ImportDecision>>(d => d[0].LocalGame.ArchiveInspection != null), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()), Times.Once());
        }

        [Test]
        public void should_refuse_uninspectable_archive_instead_of_copying_it_verbatim()
        {
            var path = @"C:\DropFolder\Game.zip".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic(), Platform = PlatformFamily.NintendoSwitch };

            GivenImportResult(path, game);

            FluentActions.Invoking(() => Subject.Execute(CommandFor(path)))
                         .Should().Throw<CommandFailedException>();

            Mocker.GetMock<IImportApprovedGame>()
                  .Verify(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_fail_the_command_when_the_file_imports()
        {
            var path = @"C:\DropFolder\Game.nup".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };

            GivenImportResult(path, game);

            FluentActions.Invoking(() => Subject.Execute(CommandFor(path))).Should().NotThrow();
        }

        [Test]
        public void should_skip_vanished_file_and_continue_with_the_rest()
        {
            var gone = @"C:\DropFolder\Gone\Chinese.doi".AsOsAgnostic();
            var present = @"C:\DropFolder\Present".AsOsAgnostic();
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(It.IsAny<int>()))
                  .Returns(game);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(present))
                  .Returns(true);

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Returns<LocalGame, DownloadClientItem>((l, d) => l);

            Mocker.GetMock<IImportApprovedGame>()
                  .Setup(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()))
                  .Returns(new List<ImportResult> { new ImportResult(new ImportDecision(new LocalGame { Path = present, Game = game })) });

            var command = new ManualImportCommand
            {
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = gone, GameId = 1, Quality = new QualityModel(Quality.Unknown), Languages = new List<Language> { Language.Unknown } },
                    new ManualImportFile { Path = present, GameId = 1, Quality = new QualityModel(Quality.Unknown), Languages = new List<Language> { Language.Unknown } }
                }
            };

            FluentActions.Invoking(() => Subject.Execute(command)).Should().NotThrow();

            Mocker.GetMock<IAggregationService>()
                  .Verify(v => v.Augment(It.Is<LocalGame>(l => l.Path == gone), It.IsAny<DownloadClientItem>()), Times.Never());

            Mocker.GetMock<IImportApprovedGame>()
                  .Verify(v => v.Import(It.Is<List<ImportDecision>>(d => d.Single().LocalGame.Path == present), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()), Times.Once());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_throw_when_tracked_download_import_item_is_null()
        {
            FluentActions.Invoking(() => Subject.GetMediaFiles(null, "downloadId", null, false))
                          .Should().NotThrow();
        }

        [Test]
        public void should_fall_back_to_download_item_output_path_when_import_item_is_null()
        {
            var result = Subject.GetMediaFiles(null, "downloadId", null, false);

            result.Should().BeEmpty();

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.FolderExists(_outputPath), Times.Once());
        }

        [Test]
        public void should_use_stored_size_for_gamefile_missing_on_disk()
        {
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var gameFile = new GameFile
            {
                Id = 7,
                GameId = 1,
                RelativePath = @"Updates\v3.0.3".AsOsAgnostic(),
                Size = 12345,
                Quality = new QualityModel(Quality.Unknown),
                Languages = new List<Language> { Language.Unknown }
            };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(1))
                  .Returns(game);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(1))
                  .Returns(new List<GameFile> { gameFile });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(It.IsAny<string>()))
                  .Throws<FileNotFoundException>();

            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.GetVideoFiles(game.Path, It.IsAny<bool>()))
                  .Returns(Array.Empty<string>());

            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.FilterPaths(game.Path, It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
                  .Returns(new List<string>());

            var items = Subject.GetMediaFiles(1);

            items.Should().ContainSingle(i => i.GameFileId == 7 && i.Size == 12345);
        }

        [Test]
        public void should_list_only_tracked_files_when_the_game_folder_does_not_exist()
        {
            // A game that was just added has no folder yet. Listing it for manual
            // import failed with DirectoryNotFoundException (a 500).
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var gameFile = new GameFile
            {
                Id = 7,
                GameId = 1,
                RelativePath = "Game.exe",
                Size = 12345,
                Quality = new QualityModel(Quality.Unknown),
                Languages = new List<Language> { Language.Unknown }
            };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(1))
                  .Returns(game);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(1))
                  .Returns(new List<GameFile> { gameFile });

            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.GetVideoFiles(game.Path, It.IsAny<bool>()))
                  .Throws<DirectoryNotFoundException>();

            var items = Subject.GetMediaFiles(1);

            items.Should().ContainSingle(i => i.GameFileId == 7);

            Mocker.GetMock<IDiskScanService>()
                  .Verify(v => v.GetVideoFiles(It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_list_nothing_when_the_game_folder_does_not_exist_and_nothing_is_tracked()
        {
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(1))
                  .Returns(game);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(1))
                  .Returns(new List<GameFile>());

            Subject.GetMediaFiles(1).Should().BeEmpty();
        }

        private List<ImportSetRole> GivenLooseFilesImported(Game game, string[] paths, params bool[] imports)
        {
            var roles = new List<ImportSetRole>();
            var call = 0;

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(It.IsAny<int>()))
                  .Returns(game);

            foreach (var path in paths)
            {
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FileExists(path))
                      .Returns(true);
            }

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Returns<LocalGame, DownloadClientItem>((l, d) => l);

            Mocker.GetMock<IImportApprovedGame>()
                  .Setup(s => s.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()))
                  .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, newDownload, item, mode) =>
                  {
                      var localGame = decisions.Single().LocalGame;
                      var succeeded = imports[call++];

                      roles.Add(localGame.SetRole);

                      return new List<ImportResult>
                      {
                          succeeded
                              ? new ImportResult(new ImportDecision(localGame))
                              : new ImportResult(new ImportDecision(localGame), "Failed to import game")
                      };
                  });

            return roles;
        }

        private static ManualImportCommand CommandFor(int gameId, params string[] paths)
        {
            return new ManualImportCommand
            {
                Files = paths.Select(path => new ManualImportFile
                {
                    Path = path,
                    GameId = gameId,
                    Quality = new QualityModel(Quality.Unknown),
                    Languages = new List<Language> { Language.Unknown }
                }).ToList()
            };
        }

        [Test]
        public void should_import_several_loose_files_of_one_game_as_one_set()
        {
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var paths = new[]
            {
                @"C:\Drop\Game\Game.exe".AsOsAgnostic(),
                @"C:\Drop\Game\Game-1.bin".AsOsAgnostic(),
                @"C:\Drop\Game\Game-2.bin".AsOsAgnostic()
            };

            var roles = GivenLooseFilesImported(game, paths, true, true, true);

            Subject.Execute(CommandFor(1, paths));

            roles.Should().Equal(ImportSetRole.Lead, ImportSetRole.Member, ImportSetRole.Member);
        }

        [Test]
        public void should_not_make_a_set_of_a_single_file()
        {
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var paths = new[] { @"C:\Drop\Game\Game.exe".AsOsAgnostic() };

            var roles = GivenLooseFilesImported(game, paths, true);

            Subject.Execute(CommandFor(1, paths));

            roles.Should().Equal(ImportSetRole.None);
        }

        [Test]
        public void should_not_make_a_set_of_files_for_different_games()
        {
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var paths = new[]
            {
                @"C:\Drop\A\Game.exe".AsOsAgnostic(),
                @"C:\Drop\B\Other.exe".AsOsAgnostic()
            };

            var roles = GivenLooseFilesImported(game, paths, true, true);

            var command = CommandFor(1, paths);
            command.Files[1].GameId = 2;

            Subject.Execute(command);

            roles.Should().Equal(ImportSetRole.None, ImportSetRole.None);
        }

        [Test]
        public void should_hand_the_lead_to_the_next_file_when_the_lead_fails_to_import()
        {
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var paths = new[]
            {
                @"C:\Drop\Game\Game.exe".AsOsAgnostic(),
                @"C:\Drop\Game\Game-1.bin".AsOsAgnostic(),
                @"C:\Drop\Game\Game-2.bin".AsOsAgnostic()
            };

            var roles = GivenLooseFilesImported(game, paths, false, true, true);

            Subject.Execute(CommandFor(1, paths));

            roles.Should().Equal(ImportSetRole.Lead, ImportSetRole.Lead, ImportSetRole.Member);
        }

        [Test]
        public void should_leave_a_vanished_file_out_of_a_games_file_list()
        {
            var game = new Game { Id = 1, Path = @"C:\Games\Game".AsOsAgnostic() };
            var kept = Path.Combine(game.Path, "Kept.iso");
            var gone = Path.Combine(game.Path, "Gone.iso");

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(1))
                  .Returns(game);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(1))
                  .Returns(new List<GameFile>());

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(game.Path))
                  .Returns(true);

            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.GetVideoFiles(game.Path, It.IsAny<bool>()))
                  .Returns(new[] { kept, gone });

            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.FilterPaths(game.Path, It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
                  .Returns(new List<string> { kept, gone });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(gone))
                  .Throws<FileNotFoundException>();

            Subject.GetMediaFiles(1).Should().ContainSingle(i => i.Path == kept);
        }
    }
}
