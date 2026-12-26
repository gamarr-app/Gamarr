using System;
using System.Collections.Generic;
using System.IO;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameFileMovingServiceTests
{
    [TestFixture]
    public class MoveGameFileFixture : CoreTest<GameFileMovingService>
    {
        private Game _game;
        private GameFile _gameFile;
        private LocalGame _localGame;

        [SetUp]
        public void Setup()
        {
            _game = Builder<Game>.CreateNew()
                                     .With(s => s.Path = @"C:\Test\Games\Game".AsOsAgnostic())
                                     .Build();

            _gameFile = Builder<GameFile>.CreateNew()
                                               .With(f => f.Path = null)
                                               .With(f => f.RelativePath = @"File.avi")
                                               .Build();

            _localGame = Builder<LocalGame>.CreateNew()
                                                 .With(l => l.Game = _game)
                                                 .With(l => l.ImportSubfolder = null)
                                                 .With(l => l.SetRole = ImportSetRole.None)
                                                 .Build();

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.BuildFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), null, null))
                  .Returns("File Name");

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.BuildFilePath(It.IsAny<Game>(), It.IsAny<string>(), It.IsAny<string>()))
                  .Returns(@"C:\Test\Games\Game\File Name.avi".AsOsAgnostic());

            var rootFolder = @"C:\Test\Games\".AsOsAgnostic();

            Mocker.GetMock<IRootFolderService>()
                .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>(), null))
                .Returns(rootFolder);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(rootFolder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(It.IsAny<string>()))
                  .Returns(true);

            // Everything exists except the place the file is going to.
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(@"C:\Test\Games\Game\File Name.avi".AsOsAgnostic()))
                  .Returns(false);

            // No import script: an unset mock answers MoveComplete, which would
            // skip the transfer.
            Mocker.GetMock<IImportScript>()
                  .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<GameFile>(), It.IsAny<TransferMode>()))
                  .Returns(ScriptImportDecision.DeferMove);
        }

        [Test]
        public void should_catch_UnauthorizedAccessException_during_folder_inheritance()
        {
            WindowsOnly();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.InheritFolderPermissions(It.IsAny<string>()))
                  .Throws<UnauthorizedAccessException>();

            Subject.MoveGameFile(_gameFile, _localGame);
        }

        [Test]
        public void should_catch_InvalidOperationException_during_folder_inheritance()
        {
            WindowsOnly();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.InheritFolderPermissions(It.IsAny<string>()))
                  .Throws<InvalidOperationException>();

            Subject.MoveGameFile(_gameFile, _localGame);
        }

        [Test]
        public void should_name_a_file_imported_alongside_the_base_through_the_import_name_builder()
        {
            // An update/DLC release has no component link yet, so the builder is
            // handed the release to find out what it is (#271).
            _localGame.ImportSubfolder = Path.Combine("Updates", "v1.5");

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.BuildImportFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), _localGame, It.IsAny<List<CustomFormat>>()))
                  .Returns(Path.Combine("Updates", "Game - v1.5"));

            Subject.MoveGameFile(_gameFile, _localGame);

            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.BuildImportFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), _localGame, It.IsAny<List<CustomFormat>>()), Times.Once());
            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.BuildFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), null, null), Times.Never());
        }

        [Test]
        public void should_name_a_base_import_with_the_plain_name_builder()
        {
            Subject.MoveGameFile(_gameFile, _localGame);

            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.BuildImportFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), It.IsAny<LocalGame>(), It.IsAny<List<CustomFormat>>()), Times.Never());
        }

        [Test]
        public void should_notify_on_game_folder_creation()
        {
            Subject.MoveGameFile(_gameFile, _localGame);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(s => s.PublishEvent<GameFolderCreatedEvent>(It.Is<GameFolderCreatedEvent>(p =>
                      p.GameFolder.IsNotNullOrWhiteSpace())), Times.Once());
        }

        [Test]
        public void should_not_notify_if_game_folder_already_exists()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_game.Path))
                  .Returns(true);

            Subject.MoveGameFile(_gameFile, _localGame);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(s => s.PublishEvent<GameFolderCreatedEvent>(It.Is<GameFolderCreatedEvent>(p =>
                      p.GameFolder.IsNotNullOrWhiteSpace())), Times.Never());
        }

        [TestCase(ImportSetRole.Lead)]
        [TestCase(ImportSetRole.Member)]
        public void should_keep_the_own_name_of_a_file_that_is_part_of_a_release(ImportSetRole role)
        {
            // The naming format renders every part of a release the same name,
            // so each part replaced the one imported before it.
            var source = @"C:\Drop\Game\Game-2.bin".AsOsAgnostic();
            var destination = @"C:\Test\Games\Game\Game-2.bin".AsOsAgnostic();

            _gameFile.Path = source;
            _localGame.Path = source;
            _localGame.SetRole = role;

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(destination))
                  .Returns(false);

            var result = Subject.MoveGameFile(_gameFile, _localGame);

            result.RelativePath.Should().Be("Game-2.bin");

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(source, destination, TransferMode.Move, false), Times.Once());

            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.BuildFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), It.IsAny<NamingConfig>(), It.IsAny<List<CustomFormat>>()), Times.Never());
        }

        [Test]
        public void should_refuse_a_destination_that_another_file_of_the_game_already_holds()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile> { new GameFile { Id = _gameFile.Id + 50, GameId = _game.Id, RelativePath = "File Name.avi" } });

            Assert.Throws<DestinationAlreadyExistsException>(() => Subject.MoveGameFile(_gameFile, _localGame));

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_refuse_a_rename_onto_the_name_of_another_file_of_the_game()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile> { new GameFile { Id = _gameFile.Id + 50, GameId = _game.Id, RelativePath = "File Name.avi" } });

            Assert.Throws<DestinationAlreadyExistsException>(() => Subject.MoveGameFile(_gameFile, _game));

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_move_next_to_other_files_of_the_game_with_different_names()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile>
                  {
                      new GameFile { Id = _gameFile.Id + 50, GameId = _game.Id, RelativePath = "Other Name.avi" },
                      new GameFile { Id = _gameFile.Id + 51, GameId = _game.Id, RelativePath = "Updates/v1.1" }
                  });

            Subject.MoveGameFile(_gameFile, _localGame);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_not_count_the_file_itself_as_holding_the_destination()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile> { new GameFile { Id = _gameFile.Id, GameId = _game.Id, RelativePath = "File Name.avi" } });

            Assert.DoesNotThrow(() => Subject.MoveGameFile(_gameFile, _game));

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_refuse_a_destination_that_already_exists_on_disk()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(@"C:\Test\Games\Game\File Name.avi".AsOsAgnostic()))
                  .Returns(true);

            Assert.Throws<DestinationAlreadyExistsException>(() => Subject.MoveGameFile(_gameFile, _localGame));

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
        }
    }

    [TestFixture]
    public class MoveFolderGameFileFixture : CoreTest<GameFileMovingService>
    {
        private Game _game;
        private GameFile _gameFile;
        private LocalGame _localGame;
        private string _sourceFolderPath;

        [SetUp]
        public void Setup()
        {
            _game = Builder<Game>.CreateNew()
                .With(s => s.Path = @"C:\Test\Games\Game".AsOsAgnostic())
                .Build();

            _gameFile = Builder<GameFile>.CreateNew()
                .With(f => f.Path = null)
                .With(f => f.RelativePath = string.Empty)
                .Build();

            _sourceFolderPath = @"C:\Downloads\Game-RUNE".AsOsAgnostic();

            _localGame = Builder<LocalGame>.CreateNew()
                .With(l => l.Game = _game)
                .With(l => l.Path = _sourceFolderPath)
                .With(l => l.ImportSubfolder = null)
                .Build();

            var rootFolder = @"C:\Test\Games\".AsOsAgnostic();

            Mocker.GetMock<IRootFolderService>()
                .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>(), null))
                .Returns(rootFolder);

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(rootFolder))
                .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(_game.Path))
                .Returns(true);

            // Source is a folder
            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(_sourceFolderPath))
                .Returns(true);

            Mocker.SetConstant<IImportGameFolders>(Mocker.Resolve<GameFolderImporter>());
        }

        [Test]
        public void should_transfer_folder_to_game_path()
        {
            Subject.MoveGameFile(_gameFile, _localGame);

            Mocker.GetMock<IDiskTransferService>()
                .Verify(v => v.TransferFolder(_sourceFolderPath, _game.Path, TransferMode.Move, It.IsAny<Func<string, bool>>()), Times.Once());
        }

        [Test]
        public void should_set_relative_path_to_the_folder_name_for_folder_move()
        {
            var result = Subject.MoveGameFile(_gameFile, _localGame);

            result.RelativePath.Should().Be("Game");
            result.GetPath(_game).Should().Be(_game.Path);
        }

        [Test]
        public void should_keep_the_import_subfolder_as_the_relative_path()
        {
            // An update imported alongside the base is not the game folder, so
            // the folder name must not displace its Updates/<version> path.
            _localGame.ImportSubfolder = @"Updates\1.2.0".AsOsAgnostic();

            var result = Subject.MoveGameFile(_gameFile, _localGame);

            result.RelativePath.Should().Be(@"Updates\1.2.0".AsOsAgnostic());
            result.IsFolder(_game).Should().BeFalse();
        }

        [Test]
        public void should_create_game_folder_if_not_exists_before_folder_transfer()
        {
            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(_game.Path))
                .Returns(false);

            Subject.MoveGameFile(_gameFile, _localGame);

            Mocker.GetMock<IDiskProvider>()
                .Verify(v => v.CreateFolder(_game.Path), Times.Once());
        }

        [Test]
        public void should_throw_if_source_folder_does_not_exist()
        {
            // Return true on first check (in MoveGameFile), false on second (in TransferGamePath)
            var callCount = 0;
            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(_sourceFolderPath))
                .Returns(() =>
                {
                    callCount++;
                    return callCount <= 1;
                });

            Assert.Throws<System.IO.DirectoryNotFoundException>(() => Subject.MoveGameFile(_gameFile, _localGame));
        }
    }
}
