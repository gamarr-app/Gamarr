using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.RomCatalog;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.RomCatalog
{
    [TestFixture]
    public class NoIntroVerificationServiceFixture : DbTest<NoIntroVerificationService, NoIntroVerificationResult>
    {
        private NoIntroCatalogEntryRepository _entryRepository;
        private NoIntroCatalogHashRepository _catalogHashRepository;
        private NoIntroVerificationResultRepository _resultRepository;
        private Game _game;
        private List<Game> _games;
        private List<GameFile> _files;
        private RenameProfile _renameProfile;

        [SetUp]
        public void Setup()
        {
            _entryRepository = Mocker.Resolve<NoIntroCatalogEntryRepository>();
            _catalogHashRepository = Mocker.Resolve<NoIntroCatalogHashRepository>();
            _resultRepository = Mocker.Resolve<NoIntroVerificationResultRepository>();

            Mocker.SetConstant<INoIntroCatalogEntryRepository>(_entryRepository);
            Mocker.SetConstant<INoIntroCatalogHashRepository>(_catalogHashRepository);
            Mocker.SetConstant<INoIntroVerificationResultRepository>(_resultRepository);
            Mocker.SetConstant<IGameFileHashRepository>(Mocker.Resolve<GameFileHashRepository>());
            Mocker.SetConstant<IGameFileHashService>(Mocker.Resolve<GameFileHashService>());

            var disk = Mocker.GetMock<IDiskProvider>();
            disk.Setup(x => x.FileExists(It.IsAny<string>())).Returns<string>(path => File.Exists(path));
            disk.Setup(x => x.FolderExists(It.IsAny<string>())).Returns<string>(path => Directory.Exists(path));
            disk.Setup(x => x.GetFileSize(It.IsAny<string>())).Returns<string>(path => new FileInfo(path).Length);
            disk.Setup(x => x.FileGetLastWrite(It.IsAny<string>())).Returns<string>(path => File.GetLastWriteTimeUtc(path));
            disk.Setup(x => x.OpenReadStream(It.IsAny<string>())).Returns<string>(path => File.OpenRead(path));

            Mocker.GetMock<INamingConfigService>()
                  .Setup(x => x.GetConfig())
                  .Returns(() => new NamingConfig { RenameProfile = _renameProfile });

            _renameProfile = RenameProfile.NoIntroCanonical;
            _games = new List<Game>();
            _files = new List<GameFile>();
            _game = GivenGame(PlatformFamily.NintendoGBA);

            Mocker.GetMock<IGameService>()
                  .Setup(x => x.GetAllGames())
                  .Returns(() => _games);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(x => x.GetFilesByGames(It.IsAny<IEnumerable<int>>()))
                  .Returns<IEnumerable<int>>(ids => _files.Where(f => ids.Contains(f.GameId)).ToList());
        }

        [Test]
        public void should_report_each_dump_as_verified_wrongly_named_unknown_or_bad()
        {
            GivenEntry("Good (USA).gba", Bytes(1));
            GivenEntry("Other (USA).gba", Bytes(2));
            GivenEntry("Bad (USA).gba", Bytes(3), isBadDump: true);
            GivenEntry("Trimmed (USA).gba", Bytes(4));

            var good = GivenFile("Good (USA).gba", Bytes(1));
            var misnamed = GivenFile("other.gba", Bytes(2));
            var bad = GivenFile("Bad (USA).gba", Bytes(3));
            var unknown = GivenFile("Mystery.gba", Bytes(5));
            var trimmed = GivenFile("Trimmed (USA).gba", Bytes(6));

            Check();

            ResultFor(good).Status.Should().Be(NoIntroVerificationStatus.Verified);
            ResultFor(misnamed).Status.Should().Be(NoIntroVerificationStatus.NameMismatch);
            ResultFor(misnamed).ExpectedFileName.Should().Be("Other (USA).gba");
            ResultFor(bad).Status.Should().Be(NoIntroVerificationStatus.BadDump);
            ResultFor(unknown).Status.Should().Be(NoIntroVerificationStatus.Unknown);
            ResultFor(unknown).Reason.Should().Be(NoIntroVerificationReason.None);
            ResultFor(trimmed).Status.Should().Be(NoIntroVerificationStatus.Unknown);
            ResultFor(trimmed).Reason.Should().Be(NoIntroVerificationReason.ContentsDiffer);
        }

        [Test]
        public void should_not_call_a_name_wrong_when_gamarr_names_the_files()
        {
            _renameProfile = RenameProfile.Gamarr;
            GivenEntry("Good (USA).gba", Bytes(1));

            var renamed = GivenFile("Good (2004).gba", Bytes(1));

            Check();

            ResultFor(renamed).Status.Should().Be(NoIntroVerificationStatus.Verified);
        }

        [Test]
        public void should_match_the_rom_inside_a_zip_and_flag_the_duplicate()
        {
            GivenEntry("Good (USA).gba", Bytes(1));

            var raw = GivenFile("Good (USA).gba", Bytes(1));
            var zipped = GivenZip("Good (USA).zip", ("whatever.gba", Bytes(1)));

            Check();

            ResultFor(zipped).Status.Should().Be(NoIntroVerificationStatus.Verified);
            ResultFor(zipped).ExpectedFileName.Should().Be("Good (USA).zip");
            ResultFor(zipped).IsDuplicate.Should().BeTrue();
            ResultFor(raw).IsDuplicate.Should().BeTrue();
        }

        [Test]
        public void should_say_why_a_file_was_not_checked()
        {
            GivenEntry("Good (USA).gba", Bytes(1));

            var broken = GivenFile("Broken.zip", Bytes(9));
            var several = GivenZip("Several.zip", ("one.gba", Bytes(1)), ("two.gba", Bytes(2)));
            var sevenZip = GivenFile("Game.7z", Bytes(1));
            var save = GivenFile("Game.sav", Bytes(1));
            var gone = GivenRecord("Gone.gba", 8);
            var folder = GivenRecord(string.Empty, 8);
            Directory.CreateDirectory(Path.Combine(_game.Path, "Updates", "1.1"));
            var update = GivenRecord(Path.Combine("Updates", "1.1"), 8);

            Check();

            _resultRepository.All().Should().OnlyContain(x => x.Status == NoIntroVerificationStatus.NotChecked);
            ResultFor(broken).Reason.Should().Be(NoIntroVerificationReason.BadArchive);
            ResultFor(several).Reason.Should().Be(NoIntroVerificationReason.MultipleFiles);
            ResultFor(sevenZip).Reason.Should().Be(NoIntroVerificationReason.UnsupportedArchive);
            ResultFor(save).Reason.Should().Be(NoIntroVerificationReason.UnsupportedFileType);
            ResultFor(gone).Reason.Should().Be(NoIntroVerificationReason.Missing);
            ResultFor(folder).Reason.Should().Be(NoIntroVerificationReason.Folder);
            ResultFor(folder).RelativePath.Should().Be(Path.GetFileName(_game.Path));
            ResultFor(update).Reason.Should().Be(NoIntroVerificationReason.Folder);
        }

        [Test]
        public void should_continue_past_a_file_that_cannot_be_read()
        {
            GivenEntry("Good (USA).gba", Bytes(1));

            var locked = GivenFile("Locked.gba", Bytes(2));
            var good = GivenFile("Good (USA).gba", Bytes(1));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(x => x.OpenReadStream(PathOf(locked)))
                  .Throws(new IOException("locked"));

            Check();

            ResultFor(locked).Status.Should().Be(NoIntroVerificationStatus.NotChecked);
            ResultFor(locked).Reason.Should().Be(NoIntroVerificationReason.Unreadable);
            ResultFor(good).Status.Should().Be(NoIntroVerificationStatus.Verified);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_only_check_platforms_with_a_loaded_catalog()
        {
            GivenEntry("Good (USA).gba", Bytes(1));

            var pc = GivenFile("setup.gba", Bytes(2), GivenGame(PlatformFamily.PC));
            var anyNintendo = GivenFile("disc.gba", Bytes(3), GivenGame(PlatformFamily.Nintendo));
            var noPlatform = GivenFile("thing.gba", Bytes(4), GivenGame(PlatformFamily.Unknown));

            Check();

            _resultRepository.All().Should().BeEmpty();

            foreach (var file in new[] { pc, anyNintendo, noPlatform })
            {
                Mocker.GetMock<IDiskProvider>().Verify(x => x.OpenReadStream(PathOf(file)), Times.Never());
            }
        }

        [Test]
        public void should_not_read_a_disc_image_on_a_console_whose_catalog_only_lists_downloads()
        {
            GivenEntry("Download.pkg", Bytes(1), PlatformFamily.SonyPS3);
            GivenEntry("Download.iso", Bytes(2), PlatformFamily.SonyPS3);

            var disc = GivenFile("Disc.iso", Bytes(3), GivenGame(PlatformFamily.SonyPS3));

            Check();

            ResultFor(disc).Reason.Should().Be(NoIntroVerificationReason.DiscImage);
            Mocker.GetMock<IDiskProvider>().Verify(x => x.OpenReadStream(PathOf(disc)), Times.Never());
        }

        [Test]
        public void should_not_read_an_unchanged_file_again_or_pile_up_results()
        {
            GivenEntry("Good (USA).gba", Bytes(1));
            var good = GivenFile("Good (USA).gba", Bytes(1));

            Check();
            Check();

            Mocker.GetMock<IDiskProvider>().Verify(x => x.OpenReadStream(PathOf(good)), Times.Once());
            _resultRepository.All().Should().ContainSingle();
        }

        [Test]
        public void should_drop_the_result_of_a_file_that_is_no_longer_known()
        {
            GivenEntry("Good (USA).gba", Bytes(1));
            var kept = GivenFile("Good (USA).gba", Bytes(1));
            var removed = GivenFile("Removed.gba", Bytes(2));
            Check();

            _files.Remove(removed);

            Subject.GetReport().Results.Should().ContainSingle(x => x.GameFileId == kept.Id && x.GameId == _game.Id);

            Check();

            _resultRepository.All().Should().ContainSingle(x => x.GameFileId == kept.Id);
        }

        [Test]
        public void should_keep_the_previous_results_when_no_file_is_on_disk()
        {
            GivenEntry("Good (USA).gba", Bytes(1));
            var good = GivenFile("Good (USA).gba", Bytes(1));
            Check();

            File.Delete(PathOf(good));
            Check();

            ResultFor(good).Status.Should().Be(NoIntroVerificationStatus.Verified);
            Mocker.GetMock<ICommandResultReporter>().Verify(x => x.Report(CommandResult.Unsuccessful), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_keep_the_previous_results_when_a_run_fails()
        {
            GivenEntry("Good (USA).gba", Bytes(1));
            var good = GivenFile("Good (USA).gba", Bytes(1));
            Check();

            Mocker.GetMock<IMediaFileService>()
                  .Setup(x => x.GetFilesByGames(It.IsAny<IEnumerable<int>>()))
                  .Throws(new InvalidOperationException("database went away"));

            Assert.Throws<InvalidOperationException>(() => Check());

            ResultFor(good).Status.Should().Be(NoIntroVerificationStatus.Verified);
        }

        [Test]
        public void should_report_what_a_check_would_look_at_without_touching_the_disk()
        {
            Subject.GetReport().HasCatalogs.Should().BeFalse();

            GivenEntry("Good (USA).gba", Bytes(1));
            GivenFile("Good (USA).gba", Bytes(1));

            // Building the subject looks for config.xml, which is not the report's doing.
            Mocker.GetMock<IDiskProvider>().Invocations.Clear();

            var report = Subject.GetReport();

            report.HasCatalogs.Should().BeTrue();
            report.FileCount.Should().Be(1);
            report.Results.Should().BeEmpty();
            Mocker.GetMock<IDiskProvider>().VerifyNoOtherCalls();
        }

        private void Check()
        {
            Subject.Execute(new CheckRomsCommand());
        }

        private NoIntroVerificationResult ResultFor(GameFile file)
        {
            return _resultRepository.All().Single(x => x.GameFileId == file.Id);
        }

        private Game GivenGame(PlatformFamily platform)
        {
            var id = _games.Count + 1;
            var game = new Game { Id = id, Platform = platform, Path = Path.Combine(TempFolder, $"game {id}") };

            Directory.CreateDirectory(game.Path);
            _games.Add(game);

            return game;
        }

        private void GivenEntry(string fileName, byte[] content, PlatformFamily platform = PlatformFamily.NintendoGBA, bool isBadDump = false)
        {
            var entry = _entryRepository.Insert(new NoIntroCatalogEntry
            {
                CatalogSourceId = 1,
                SystemKey = "fixture",
                CanonicalName = Path.GetFileNameWithoutExtension(fileName),
                CanonicalFileName = fileName,
                PlatformFamily = platform
            });

            using var sha1 = SHA1.Create();

            _catalogHashRepository.Insert(new NoIntroCatalogHash
            {
                CatalogEntryId = entry.Id,
                HashType = "sha1",
                HashValue = BitConverter.ToString(sha1.ComputeHash(content)).Replace("-", string.Empty),
                IsPrimary = true,
                IsBadDump = isBadDump
            });
        }

        private GameFile GivenRecord(string relativePath, long size, Game game = null)
        {
            var file = new GameFile
            {
                Id = _files.Count + 1,
                GameId = (game ?? _game).Id,
                RelativePath = relativePath,
                Size = size
            };

            _files.Add(file);

            return file;
        }

        private GameFile GivenFile(string fileName, byte[] content, Game game = null)
        {
            File.WriteAllBytes(Path.Combine((game ?? _game).Path, fileName), content);

            return GivenRecord(fileName, content.Length, game);
        }

        private GameFile GivenZip(string archiveName, params (string Name, byte[] Content)[] members)
        {
            var path = Path.Combine(_game.Path, archiveName);

            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (var member in members)
                {
                    using var stream = archive.CreateEntry(member.Name).Open();
                    stream.Write(member.Content, 0, member.Content.Length);
                }
            }

            return GivenRecord(archiveName, new FileInfo(path).Length);
        }

        private string PathOf(GameFile file)
        {
            return Path.Combine(_games.Single(x => x.Id == file.GameId).Path, file.RelativePath);
        }

        private static byte[] Bytes(byte seed)
        {
            return new[] { seed, seed, seed, seed };
        }
    }
}
