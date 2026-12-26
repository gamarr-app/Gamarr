using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.History;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation.Aggregators;
using NzbDrone.Core.MediaFiles.GameImport.Manual;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Test.Qualities;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    // A PlayStation release laid out as baseGame.pkg beside DLC/, Update/ and
    // Backports/ (gamarr-app/Gamarr#314), through the real import and scan
    // services on a real disk.
    [TestFixture]
    public class ConsolePackageImportFixture : CoreTest
    {
        private const string BasePackage = "baseGame.pkg";
        private const string Backport = "Backports/Backport 4.03.zip";

        private static readonly Dictionary<string, int> Release = new ()
        {
            { BasePackage, 2000 },

            // Larger than the base, which size alone would call the game.
            { "DLC/Big Expansion.pkg", 5000 },
            { "DLC/Map.1.pkg", 100 },
            { "DLC/Map.2.pkg", 200 },
            { "Update/Game Title v1.02.pkg", 300 }
        };

        private static readonly string[] Records =
        {
            "Game Title.pkg",
            "DLC/Big Expansion.pkg",
            "DLC/Map.1.pkg",
            "DLC/Map.2.pkg",
            "Updates/Game Title v1.02.pkg"
        };

        private string _library;
        private string _download;
        private Game _game;
        private List<GameFile> _records;
        private int _lastId;

        [SetUp]
        public void Setup()
        {
            _library = Path.Combine(TempFolder, "library");
            _download = Path.Combine(TempFolder, "downloads", "Game.Title.PS5-GRP");
            Directory.CreateDirectory(_library);
            Directory.CreateDirectory(_download);

            _records = new List<GameFile>();
            _lastId = 0;

            _game = new Game
            {
                Id = 1,
                Path = Path.Combine(_library, "Game Title"),
                Platform = PlatformFamily.SonyPS5,
                QualityProfile = new QualityProfile { Items = QualityFixture.GetDefaultQualities() }
            };
            _game.Title = "Game Title";

            GivenDisk();
            GivenDatabase();
            GivenServices();
        }

        [Test]
        public void should_import_a_downloaded_folder_package_by_package()
        {
            GivenReleaseFolder(_download);

            var results = WhenDownloadIsImported(_download);

            ShouldAllBeImported(results, Records.Length);
            ShouldHaveImportedTheRelease();

            // What was left behind on purpose is still there.
            File.Exists(Path.Combine(_download, Backport)).Should().BeTrue();

            ShouldSurviveARescan();
        }

        [Test]
        public void should_list_and_manually_import_a_folder_package_by_package()
        {
            GivenReleaseFolder(_download);

            var items = Mocker.Resolve<ManualImportService>().GetMediaFiles(_download, null, _game.Id, false);

            items.Select(i => Normalize(Path.GetRelativePath(_download, i.Path))).Should().BeEquivalentTo(Release.Keys);
            items.SelectMany(i => i.Rejections).Should().BeEmpty();

            WhenManuallyImported(items);

            ShouldHaveImportedTheRelease();
            File.Exists(Path.Combine(_download, Backport)).Should().BeTrue();

            ShouldSurviveARescan();
        }

        [Test]
        public void should_extract_an_archived_release_package_by_package()
        {
            var archive = GivenReleaseArchive();

            var results = WhenDownloadIsImported(_download);

            ShouldAllBeImported(results, Records.Length);
            ShouldHaveImportedTheRelease();
            File.Exists(archive).Should().BeTrue();

            ShouldSurviveARescan();

            // The archive stays in the download, so the folder is not cleaned up.
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_manually_import_an_archived_release_package_by_package()
        {
            var archive = GivenReleaseArchive();

            var items = Mocker.Resolve<ManualImportService>().GetMediaFiles(_download, null, _game.Id, false);

            items.Should().ContainSingle();
            items[0].Rejections.Should().BeEmpty();

            WhenManuallyImported(items);

            ShouldHaveImportedTheRelease();
            File.Exists(archive).Should().BeTrue();

            ShouldSurviveARescan();
        }

        [TestCase(PlatformFamily.PlayStation)]
        [TestCase(PlatformFamily.SonyPS3)]
        [TestCase(PlatformFamily.SonyPS4)]
        [TestCase(PlatformFamily.SonyPS5)]
        [TestCase(PlatformFamily.SonyPSP)]
        [TestCase(PlatformFamily.SonyPSVita)]
        public void should_import_a_loose_package(PlatformFamily platform)
        {
            _game.Platform = platform;

            var file = GivenFile(_download, BasePackage, 2000);

            var results = WhenDownloadIsImported(file);

            ShouldAllBeImported(results, 1);
            RecordPaths().Should().BeEquivalentTo("Game Title.pkg");

            ShouldSurviveARescan();
        }

        [Test]
        public void should_refuse_a_lone_package_for_a_mac_game()
        {
            _game.Platform = PlatformFamily.Mac;

            var file = GivenFile(_download, BasePackage, 2000);

            var results = WhenDownloadIsImported(file);

            results.Should().OnlyContain(r => r.Result != ImportResultType.Imported);
            _records.Should().BeEmpty();
            File.Exists(file).Should().BeTrue();
        }

        [Test]
        public void should_keep_packages_apart_when_scanning_a_folder_laid_out_by_hand()
        {
            GivenFile(_game.Path, BasePackage, 2000);
            GivenFile(_game.Path, "DLC/Big Expansion.pkg", 5000);
            GivenFile(_game.Path, "Updates/Game Title v1.02.pkg", 300);
            GivenFile(_game.Path, Backport, 9000);

            Mocker.Resolve<IDiskScanService>().Scan(_game);

            RecordPaths().Should().BeEquivalentTo(BasePackage, "DLC/Big Expansion.pkg", "Updates/Game Title v1.02.pkg");
            _game.GameFileId.Should().Be(_records.Single(f => Normalize(f.RelativePath) == BasePackage).Id);
        }

        private void ShouldHaveImportedTheRelease()
        {
            RecordPaths().Should().BeEquivalentTo(Records);

            // The base is the base package, not the larger DLC.
            _records.Single(f => Normalize(f.RelativePath) == "Game Title.pkg").Size.Should().Be(2000);
            _records.Single(f => Normalize(f.RelativePath) == "DLC/Big Expansion.pkg").Size.Should().Be(5000);

            foreach (var record in _records)
            {
                new FileInfo(Path.Combine(_game.Path, record.RelativePath)).Length.Should().Be(record.Size);
            }
        }

        private void ShouldSurviveARescan()
        {
            var before = _records.Select(f => new { f.Id, f.RelativePath, f.Size }).ToList();

            Mocker.Resolve<IDiskScanService>().Scan(_game);

            _records.Select(f => new { f.Id, f.RelativePath, f.Size }).Should().BeEquivalentTo(before);
            _game.GameFileId.Should().Be(_records.Single(f => Normalize(f.RelativePath) == "Game Title.pkg").Id);
        }

        private static void ShouldAllBeImported(List<ImportResult> results, int count)
        {
            results.SelectMany(r => r.Errors).Should().BeEmpty();
            results.Should().HaveCount(count);
            results.Should().OnlyContain(r => r.Result == ImportResultType.Imported);
        }

        private IEnumerable<string> RecordPaths()
        {
            return _records.Select(f => Normalize(f.RelativePath)).ToList();
        }

        private static string Normalize(string path)
        {
            return path.Replace('\\', '/');
        }

        private List<ImportResult> WhenDownloadIsImported(string path)
        {
            var item = new DownloadClientItem
            {
                DownloadId = "1",
                Title = "Game.Title.PS5-GRP",
                OutputPath = new OsPath(path),
                CanMoveFiles = true
            };

            return Mocker.Resolve<IDownloadedGameImportService>().ProcessPath(path, ImportMode.Auto, _game, item);
        }

        private void WhenManuallyImported(List<ManualImportItem> items)
        {
            var files = items.Select(i => new ManualImportFile
            {
                Path = i.Path,
                FolderName = i.FolderName,
                GameId = _game.Id,
                Quality = i.Quality,
                Languages = i.Languages,
                ReleaseGroup = i.ReleaseGroup
            }).ToList();

            Mocker.Resolve<ManualImportService>().Execute(new ManualImportCommand { Files = files, ImportMode = ImportMode.Copy });
        }

        private static string GivenFile(string folder, string relativePath, int size)
        {
            var path = Path.Combine(folder, relativePath.Replace('/', Path.DirectorySeparatorChar));

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[size]);

            return path;
        }

        private static void GivenReleaseFolder(string folder)
        {
            foreach (var file in Release)
            {
                GivenFile(folder, file.Key, file.Value);
            }

            GivenFile(folder, Backport, 400);
            GivenFile(folder, "Backports/Backport 5.05.zip", 500);
        }

        private string GivenReleaseArchive()
        {
            var content = Path.Combine(TempFolder, "content");

            GivenReleaseFolder(Path.Combine(content, "Game Title"));

            var archive = Path.Combine(_download, "game.title.ps5-grp.zip");

            ZipFile.CreateFromDirectory(content, archive);

            return archive;
        }

        private void GivenDisk()
        {
            var disk = Mocker.GetMock<IDiskProvider>();

            disk.Setup(s => s.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            disk.Setup(s => s.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            disk.Setup(s => s.GetDirectories(It.IsAny<string>())).Returns<string>(Directory.GetDirectories);
            disk.Setup(s => s.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                .Returns<string, bool>((path, recursive) =>
                    Directory.GetFiles(path, "*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly));
            disk.Setup(s => s.GetFileSize(It.IsAny<string>())).Returns<string>(path => new FileInfo(path).Length);
            disk.Setup(s => s.GetFolderSize(It.IsAny<string>()))
                .Returns<string>(path => Directory.GetFiles(path, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length));
            disk.Setup(s => s.GetParentFolder(It.IsAny<string>())).Returns<string>(Path.GetDirectoryName);
            disk.Setup(s => s.CreateFolder(It.IsAny<string>())).Callback<string>(path => Directory.CreateDirectory(path));
            disk.Setup(s => s.OpenWriteStream(It.IsAny<string>())).Returns<string>(File.Create);
            disk.Setup(s => s.DeleteFile(It.IsAny<string>())).Callback<string>(File.Delete);
            disk.Setup(s => s.DeleteFolder(It.IsAny<string>(), It.IsAny<bool>())).Callback<string, bool>(Directory.Delete);
            disk.Setup(s => s.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback<string, string, bool>((source, destination, overwrite) => File.Move(source, destination, overwrite));

            Mocker.GetMock<IDiskTransferService>()
                  .Setup(s => s.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()))
                  .Callback<string, string, TransferMode, bool>((source, destination, mode, overwrite) =>
                  {
                      if (mode == TransferMode.Move)
                      {
                          File.Move(source, destination, overwrite);
                      }
                      else
                      {
                          File.Copy(source, destination, overwrite);
                      }
                  });
        }

        // The records as the database would keep them.
        private void GivenDatabase()
        {
            var mediaFiles = Mocker.GetMock<IMediaFileService>();

            mediaFiles.Setup(s => s.Add(It.IsAny<GameFile>()))
                      .Returns<GameFile>(file =>
                      {
                          file.Id = ++_lastId;
                          _records.Add(file);
                          return file;
                      });
            mediaFiles.Setup(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()))
                      .Callback<GameFile, DeleteMediaFileReason>((file, reason) => _records.RemoveAll(f => f.Id == file.Id));
            mediaFiles.Setup(s => s.GetFilesByGame(_game.Id)).Returns(() => _records.ToList());
            mediaFiles.Setup(s => s.GetFilesWithRelativePath(_game.Id, It.IsAny<string>()))
                      .Returns<int, string>((id, path) => _records.Where(f => f.RelativePath == path).ToList());

            Mocker.GetMock<IGameService>().Setup(s => s.GetGame(_game.Id)).Returns(_game);
            Mocker.GetMock<IGameComponentRepository>().Setup(s => s.GetByGame(_game.Id)).Returns(new List<GameComponent>());
            Mocker.GetMock<IHistoryService>().Setup(s => s.FindByDownloadId(It.IsAny<string>())).Returns(new List<GameHistory>());
        }

        private void GivenServices()
        {
            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>(), It.IsAny<List<RootFolder>>()))
                  .Returns(_library);

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.BuildFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), It.IsAny<NamingConfig>(), It.IsAny<List<CustomFormat>>()))
                  .Returns("Game Title");
            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.BuildFilePath(It.IsAny<Game>(), It.IsAny<string>(), It.IsAny<string>()))
                  .Returns<Game, string, string>((game, name, extension) => Path.Combine(game.Path, name + extension));

            Mocker.GetMock<ICustomFormatCalculationService>()
                  .Setup(s => s.ParseCustomFormat(It.IsAny<LocalGame>()))
                  .Returns(new List<CustomFormat>());

            Mocker.GetMock<IImportScript>()
                  .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<GameFile>(), It.IsAny<TransferMode>()))
                  .Returns(ScriptImportDecision.DeferMove);

            Mocker.SetConstant<IGameArchiveService>(Mocker.Resolve<GameArchiveService>());
            Mocker.SetConstant<IGameArchiveExtractor>(Mocker.Resolve<GameArchiveExtractor>());

            Mocker.SetConstant<IEnumerable<IAggregateLocalGame>>(new IAggregateLocalGame[]
            {
                new UnknownQualityAggregator(),
                Mocker.Resolve<AggregatePackageRole>()
            });
            Mocker.SetConstant<IAggregationService>(Mocker.Resolve<AggregationService>());

            Mocker.SetConstant<IEnumerable<IImportDecisionEngineSpecification>>(new IImportDecisionEngineSpecification[]
            {
                Mocker.Resolve<NotExecutableSpecification>(),
                Mocker.Resolve<NotMultiPartSpecification>(),
                Mocker.Resolve<NotArchiveSpecification>()
            });
            Mocker.SetConstant<IMakeImportDecision>(Mocker.Resolve<ImportDecisionMaker>());

            Mocker.SetConstant<IMoveGameFiles>(Mocker.Resolve<GameFileMovingService>());
            Mocker.SetConstant<IUpgradeMediaFiles>(Mocker.Resolve<UpgradeMediaFileService>());
            Mocker.SetConstant<IImportApprovedGame>(Mocker.Resolve<ImportApprovedGame>());

            Mocker.SetConstant<IComponentFolderService>(Mocker.Resolve<ComponentFolderService>());
            Mocker.SetConstant<IGameFolderReconciler>(Mocker.Resolve<GameFolderReconciler>());
            Mocker.SetConstant<IDiskScanService>(Mocker.Resolve<DiskScanService>());

            Mocker.SetConstant<IDownloadedGameImportService>(Mocker.Resolve<DownloadedGameImportService>());

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.FilterExistingFiles(It.IsAny<List<string>>(), It.IsAny<Game>()))
                  .Returns<List<string>, Game>((files, game) => files);
        }

        private class UnknownQualityAggregator : IAggregateLocalGame
        {
            public int Order => 1;

            public LocalGame Aggregate(LocalGame localGame, DownloadClientItem downloadClientItem)
            {
                localGame.Quality = new QualityModel(Quality.Unknown);
                localGame.Languages = new List<Language> { Language.Unknown };

                return localGame;
            }
        }
    }
}
