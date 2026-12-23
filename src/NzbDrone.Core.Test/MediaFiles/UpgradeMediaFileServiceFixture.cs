using System.IO;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    public class UpgradeMediaFileServiceFixture : CoreTest<UpgradeMediaFileService>
    {
        private GameFile _gameFile;
        private LocalGame _localGame;

        [SetUp]
        public void Setup()
        {
            _localGame = new LocalGame();
            _localGame.Game = new Game
            {
                Path = @"C:\Test\Games\Game".AsOsAgnostic()
            };

            _gameFile = Builder<GameFile>
                  .CreateNew()
                  .Build();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.FolderExists(Directory.GetParent(_localGame.Game.Path).FullName))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.FileExists(It.IsAny<string>()))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.GetParentFolder(It.IsAny<string>()))
                  .Returns<string>(c => Path.GetDirectoryName(c));
        }

        private void GivenSingleGameWithSingleGameFile()
        {
            _localGame.Game.GameFileId = 1;
            _localGame.Game.GameFile =
                new GameFile
                {
                    Id = 1,
                    RelativePath = @"A.Game.2019.avi",
                };
        }

        [Test]
        public void should_delete_single_game_file_once()
        {
            GivenSingleGameWithSingleGameFile();

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Once());
        }

        [Test]
        public void should_not_recycle_the_existing_base_for_a_further_file_of_the_same_release()
        {
            // The lead file of the release replaced the old base. The parts that
            // follow must not recycle the lead (and each other) as "the old base".
            GivenSingleGameWithSingleGameFile();
            _localGame.SetRole = ImportSetRole.Member;

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
            Mocker.GetMock<IMoveGameFiles>().Verify(v => v.MoveGameFile(_gameFile, _localGame), Times.Once());
        }

        [Test]
        public void should_still_replace_the_existing_base_for_the_lead_file_of_a_release()
        {
            GivenSingleGameWithSingleGameFile();
            _localGame.SetRole = ImportSetRole.Lead;

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Once());
        }

        private void GivenImportIsUnplayable()
        {
            Mocker.GetMock<IGameArchiveService>()
                  .Setup(c => c.FindUnplayableImportReason(_localGame))
                  .Returns("The release folder holds the archive 'Game.7z' which was not extracted");
        }

        [Test]
        public void should_not_touch_the_existing_file_for_an_import_that_is_not_playable()
        {
            // The existing base was recycled before the new one was moved in; with
            // the recycle bin off that deleted a working game for a .7z.
            GivenSingleGameWithSingleGameFile();
            GivenImportIsUnplayable();

            Assert.Throws<UnplayableImportException>(() => Subject.UpgradeGameFile(_gameFile, _localGame));

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
            Mocker.GetMock<IMoveGameFiles>().Verify(v => v.MoveGameFile(It.IsAny<GameFile>(), It.IsAny<LocalGame>()), Times.Never());
            Mocker.GetMock<IMoveGameFiles>().Verify(v => v.CopyGameFile(It.IsAny<GameFile>(), It.IsAny<LocalGame>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_move_a_component_that_is_not_playable_either()
        {
            GivenSingleGameWithSingleGameFile();
            GivenImportIsUnplayable();
            _localGame.FileGameInfo = new ParsedGameInfo { ContentType = ReleaseContentType.UpdateOnly };

            Assert.Throws<UnplayableImportException>(() => Subject.UpgradeGameFile(_gameFile, _localGame, true));

            Mocker.GetMock<IMoveGameFiles>().Verify(v => v.CopyGameFile(It.IsAny<GameFile>(), It.IsAny<LocalGame>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_refuse_to_recycle_existing_file_that_is_the_import_source_through_another_path()
        {
            // A share and the drive mapped to it: recycling "the old file" would
            // delete the file being imported.
            GivenSingleGameWithSingleGameFile();

            var existingPath = _localGame.Game.GameFile.GetPath(_localGame.Game);
            _localGame.Path = @"C:\Share\Games\Game\A.Game.2019.avi".AsOsAgnostic();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.IsSameFile(_localGame.Path, existingPath))
                  .Returns(true);

            Assert.Throws<SameFileOnDiskException>(() => Subject.UpgradeGameFile(_gameFile, _localGame));

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
            Mocker.GetMock<IMoveGameFiles>().Verify(v => v.MoveGameFile(It.IsAny<GameFile>(), It.IsAny<LocalGame>()), Times.Never());
        }

        [Test]
        public void should_refuse_to_recycle_game_folder_that_contains_the_import_source_through_another_path()
        {
            _localGame.Game.GameFileId = 1;
            _localGame.Game.GameFile = new GameFile { Id = 1, RelativePath = string.Empty };

            var shareFolder = @"C:\Share\Games\Game".AsOsAgnostic();
            _localGame.Path = Path.Combine(shareFolder, "Disc1");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.IsSameFile(shareFolder, _localGame.Game.Path))
                  .Returns(true);

            Assert.Throws<SameFileOnDiskException>(() => Subject.UpgradeGameFile(_gameFile, _localGame));

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_keep_component_folders_when_replacing_a_base_recorded_by_its_folder_name()
        {
            // As read from the database: no Game attached to the file record.
            var gamePath = _localGame.Game.Path;
            var dlc = Path.Combine(gamePath, "DLC");
            var data = Path.Combine(gamePath, "Data");

            _localGame.Game.GameFileId = 1;
            _localGame.Game.GameFile = new GameFile { Id = 1, RelativePath = "Game" };

            Mocker.GetMock<IDiskProvider>().Setup(c => c.FileExists(gamePath)).Returns(false);
            Mocker.GetMock<IDiskProvider>().Setup(c => c.FolderExists(gamePath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(c => c.FolderExists(dlc)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(c => c.GetDirectories(gamePath)).Returns(new[] { dlc, data });
            Mocker.GetMock<IDiskProvider>().Setup(c => c.GetFiles(gamePath, It.IsAny<bool>())).Returns(new[] { Path.Combine(gamePath, "game.exe") });

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(data), Times.Once());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(gamePath), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(dlc), Times.Never());
        }

        [Test]
        public void should_recycle_existing_file_that_sits_directly_in_the_root_folder()
        {
            // Primary file whose parent IS the root folder (the game's own
            // parent): GetRelativePath throws on equal paths (#276).
            _localGame.Game.GameFileId = 1;
            _localGame.Game.GameFile = new GameFile { Id = 1, RelativePath = Path.Combine("..", "A.Game.2019.nup") };

            var root = Path.GetDirectoryName(_localGame.Game.Path);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.GetParentFolder(_localGame.Game.GameFile.GetPath(_localGame.Game)))
                  .Returns(root);

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), string.Empty), Times.Once());
        }

        [Test]
        public void should_import_update_release_alongside_existing_file_without_deleting()
        {
            GivenSingleGameWithSingleGameFile();

            _localGame.Quality = new NzbDrone.Core.Qualities.QualityModel(NzbDrone.Core.Qualities.Quality.UpdateOnly);
            _localGame.FileGameInfo = new ParsedGameInfo
            {
                GameVersion = new NzbDrone.Core.Qualities.GameVersion(1, 5)
            };

            Subject.UpgradeGameFile(_gameFile, _localGame);

            // Base game must remain untouched
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            // The update gets its own subfolder unit
            _localGame.ImportSubfolder.Should().Be(Path.Combine("Updates", "v1.5"));
            Mocker.GetMock<IMoveGameFiles>().Verify(v => v.MoveGameFile(_gameFile, _localGame), Times.Once());
        }

        [Test]
        public void should_import_dlc_release_alongside_existing_file_into_dlc_subfolder()
        {
            GivenSingleGameWithSingleGameFile();

            _localGame.Path = @"C:\Downloads\Game.Beach.Pack.DLC-GROUP".AsOsAgnostic();
            _localGame.Quality = new NzbDrone.Core.Qualities.QualityModel(NzbDrone.Core.Qualities.Quality.Scene);
            _localGame.FileGameInfo = new ParsedGameInfo
            {
                ContentType = ReleaseContentType.DlcOnly
            };

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
            _localGame.ImportSubfolder.Should().Be(Path.Combine("DLC", "Game.Beach.Pack.DLC-GROUP"));
            Mocker.GetMock<IMoveGameFiles>().Verify(v => v.MoveGameFile(_gameFile, _localGame), Times.Once());
        }

        // #275: a single-file DLC torrent is named after its .nsp, which parses
        // Unknown; only the grabbed release title says DLC. It must not replace
        // the base.
        [Test]
        public void should_import_grabbed_dlc_alongside_base_when_file_name_says_nothing()
        {
            GivenSingleGameWithSingleGameFile();

            _localGame.Path = @"C:\Downloads\Monster Hunter Rise Sunbreak Deluxe Kit [0100B0401174308A][0].nsp".AsOsAgnostic();
            _localGame.Quality = new NzbDrone.Core.Qualities.QualityModel(NzbDrone.Core.Qualities.Quality.Scene);
            _localGame.FileGameInfo = new ParsedGameInfo { ContentType = ReleaseContentType.Unknown };
            _localGame.Release = new GrabbedReleaseInfo(new System.Collections.Generic.List<NzbDrone.Core.History.GameHistory>
            {
                new NzbDrone.Core.History.GameHistory
                {
                    SourceTitle = "Monster Hunter Rise: Sunbreak - Deluxe Kit (2021) [Switch / Multi-Language / USA / GameDOX] [DLC]",
                    Date = System.DateTime.UtcNow
                }
            });

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
            _localGame.ImportSubfolder.Should().StartWith("DLC");
        }

        [Test]
        public void should_import_dlc_into_its_subfolder_even_when_no_file_is_recorded()
        {
            _localGame.Path = @"C:\Downloads\Game.Beach.Pack.DLC-GROUP".AsOsAgnostic();
            _localGame.Quality = new NzbDrone.Core.Qualities.QualityModel(NzbDrone.Core.Qualities.Quality.Scene);
            _localGame.FileGameInfo = new ParsedGameInfo { ContentType = ReleaseContentType.DlcOnly };

            Subject.UpgradeGameFile(_gameFile, _localGame);

            _localGame.ImportSubfolder.Should().StartWith("DLC");
        }

        [Test]
        public void should_not_recycle_a_dlc_unit_the_primary_pointer_sits_on()
        {
            _localGame.Game.GameFileId = 1;
            _localGame.Game.GameFile = new GameFile { Id = 1, RelativePath = "DLC/Some.DLC/file.nsp" };
            _localGame.Quality = new NzbDrone.Core.Qualities.QualityModel(NzbDrone.Core.Qualities.Quality.Scene);
            _localGame.FileGameInfo = new ParsedGameInfo();

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            // The pointer sitting on a component unit is an anomaly worth a
            // log line, so the warning is part of the contract.
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_replace_existing_file_for_full_release_even_when_versioned()
        {
            GivenSingleGameWithSingleGameFile();

            _localGame.Quality = new NzbDrone.Core.Qualities.QualityModel(NzbDrone.Core.Qualities.Quality.Repack);
            _localGame.FileGameInfo = new ParsedGameInfo
            {
                GameVersion = new NzbDrone.Core.Qualities.GameVersion(2, 0)
            };

            Subject.UpgradeGameFile(_gameFile, _localGame);

            // Full releases (repack of the whole game at a newer version)
            // still replace, exactly as before phase 0.
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), DeleteMediaFileReason.Upgrade), Times.Once());
        }

        [Test]
        public void should_delete_game_file_from_database()
        {
            GivenSingleGameWithSingleGameFile();

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), DeleteMediaFileReason.Upgrade), Times.Once());
        }

        [Test]
        public void should_delete_existing_file_fromdb_if_file_doesnt_exist()
        {
            GivenSingleGameWithSingleGameFile();

            Mocker.GetMock<IDiskProvider>()
                .Setup(c => c.FileExists(It.IsAny<string>()))
                .Returns(false);

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(_localGame.Game.GameFile, DeleteMediaFileReason.Upgrade), Times.Once());

            ExceptionVerification.IgnoreWarns();
        }

        [Test]
        public void should_not_try_to_recyclebin_existing_file_if_file_doesnt_exist()
        {
            GivenSingleGameWithSingleGameFile();

            Mocker.GetMock<IDiskProvider>()
                .Setup(c => c.FileExists(It.IsAny<string>()))
                .Returns(false);

            Subject.UpgradeGameFile(_gameFile, _localGame);

            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());

            ExceptionVerification.IgnoreWarns();
        }

        [Test]
        public void should_not_recycle_an_update_folder_unit_on_a_base_import()
        {
            // The record being replaced can be an update/DLC folder inside the
            // game folder: not the game folder itself, so the folder branch
            // doesn't catch it, and FileExists is false for a directory. That
            // left the folder on disk and deleted its row (#215).
            _localGame.Game.GameFileId = 1;
            _localGame.Game.GameFile = new GameFile
            {
                Id = 1,
                RelativePath = Path.Combine("Updates", "4.9.1")
            };

            var existingPath = Path.Combine(_localGame.Game.Path, Path.Combine("Updates", "4.9.1"));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.FileExists(It.IsAny<string>()))
                  .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.FolderExists(existingPath))
                  .Returns(true);

            Subject.UpgradeGameFile(_gameFile, _localGame);

            // Superseded by #275: a base import is not allowed to recycle a
            // DLC/update unit just because the primary pointer sits on it.
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IRecycleBinProvider>().Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            ExceptionVerification.IgnoreWarns();
        }

        [Test]
        public void should_return_old_game_file_in_oldFiles()
        {
            GivenSingleGameWithSingleGameFile();

            Subject.UpgradeGameFile(_gameFile, _localGame).OldFiles.Count.Should().Be(1);
        }

        [Test]
        public void should_throw_if_there_are_existing_game_files_and_the_root_folder_is_missing()
        {
            GivenSingleGameWithSingleGameFile();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(c => c.FolderExists(Directory.GetParent(_localGame.Game.Path).FullName))
                  .Returns(false);

            Assert.Throws<RootFolderNotFoundException>(() => Subject.UpgradeGameFile(_gameFile, _localGame));

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Delete(_localGame.Game.GameFile, DeleteMediaFileReason.Upgrade), Times.Never());
        }
    }
}
