using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Games;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    public class RenameGameFileServiceFixture : CoreTest<RenameGameFileService>
    {
        private Game _game;
        private List<GameFile> _gameFiles;

        [SetUp]
        public void Setup()
        {
            _game = Builder<Game>.CreateNew()
                                     .Build();

            _gameFiles = Builder<GameFile>.CreateListOfSize(2)
                                                .All()
                                                .With(e => e.GameId = _game.Id)
                                                .Build()
                                                .ToList();

            // Rename skips records with no extension (Sentry 7874915897)
            foreach (var gameFile in _gameFiles)
            {
                gameFile.RelativePath = $"game{gameFile.Id}.exe";
            }

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(It.IsAny<string>()))
                  .Returns(true);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(_game.Id))
                  .Returns(_game);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindGame(_game.Id))
                  .Returns(_game);
        }

        private void GivenNoGameFiles()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile>());
        }

        private void GivenGameFiles()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(_gameFiles);
        }

        private void GivenMovedFiles()
        {
            Mocker.GetMock<IMoveGameFiles>()
                  .Setup(s => s.MoveGameFile(It.IsAny<GameFile>(), _game));
        }

        [Test]
        public void should_not_publish_event_if_no_files_to_rename()
        {
            GivenNoGameFiles();

            Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { 1 }));

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<GameRenamedEvent>()), Times.Never());
        }

        [Test]
        public void should_not_publish_event_if_no_files_are_renamed()
        {
            GivenGameFiles();

            Mocker.GetMock<IMoveGameFiles>()
                  .Setup(s => s.MoveGameFile(It.IsAny<GameFile>(), It.IsAny<Game>()))
                  .Throws(new SameFilenameException("Same file name", "Filename"));

            Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { 1 }));

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<GameRenamedEvent>()), Times.Never());
        }

        [Test]
        public void should_publish_event_if_files_are_renamed()
        {
            GivenGameFiles();
            GivenMovedFiles();

            Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { 1 }));

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<GameRenamedEvent>()), Times.Once());
        }

        [Test]
        public void should_update_moved_files()
        {
            GivenGameFiles();
            GivenMovedFiles();

            Subject.Execute(new RenameFilesCommand(_game.Id, _gameFiles.Select(f => f.Id).ToList()));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<GameFile>()), Times.Exactly(2));
        }

        [Test]
        public void should_not_rename_a_file_onto_the_name_of_another_file()
        {
            GivenGameFiles();

            Mocker.GetMock<IMoveGameFiles>()
                  .Setup(s => s.MoveGameFile(It.IsAny<GameFile>(), It.IsAny<Game>()))
                  .Throws(new DestinationAlreadyExistsException("Destination already belongs to another file."));

            Assert.DoesNotThrow(() => Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { _gameFiles[0].Id })));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<GameFile>()), Times.Never());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<GameRenamedEvent>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_offer_only_one_of_several_files_that_would_get_the_same_name()
        {
            // The naming format has no token that tells the parts of a release
            // apart, so every part would be renamed to the same name.
            _game.Path = @"C:\Games\Game".AsOsAgnostic();

            Mocker.GetMock<IGameService>()
                .Setup(s => s.FindGames(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<Game> { _game });

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesByGames(It.IsAny<IEnumerable<int>>()))
                .Returns(_gameFiles);

            Mocker.GetMock<IBuildFileNames>()
                .Setup(s => s.BuildFileName(It.IsAny<Game>(), It.IsAny<GameFile>(), null, null))
                .Returns("Same Name");

            Mocker.GetMock<IBuildFileNames>()
                .Setup(s => s.BuildFilePath(It.IsAny<Game>(), "Same Name", ".exe"))
                .Returns(System.IO.Path.Combine(_game.Path, "Same Name.exe"));

            var previews = Subject.GetRenamePreviews(new List<int> { _game.Id });

            previews.Should().ContainSingle();
            previews.Single().GameFileId.Should().Be(_gameFiles[0].Id);
            previews.Single().NewPath.Should().Be("Same Name.exe");
        }

        [Test]
        public void should_only_rename_selected_gamefiles()
        {
            GivenGameFiles();
            GivenMovedFiles();

            Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { _gameFiles[0].Id }));

            Mocker.GetMock<IMoveGameFiles>()
                  .Verify(v => v.MoveGameFile(_gameFiles[0], _game), Times.Once());

            Mocker.GetMock<IMoveGameFiles>()
                  .Verify(v => v.MoveGameFile(_gameFiles[1], _game), Times.Never());
        }

        [Test]
        public void should_rename_remaining_files_when_selected_files_no_longer_exist()
        {
            // The command is queued; a rescan can delete or replace a selected
            // file before it runs, and another game's file id must not be renamed
            // under this game (Sentry DOTNET-ASPNETCORE-53).
            GivenGameFiles();
            GivenMovedFiles();

            var otherGameFile = Builder<GameFile>.CreateNew()
                .With(e => e.Id = 50)
                .With(e => e.GameId = _game.Id + 1)
                .With(e => e.RelativePath = "other.exe")
                .Build();

            var files = new List<int> { _gameFiles[0].Id, 99, otherGameFile.Id };

            Assert.DoesNotThrow(() => Subject.Execute(new RenameFilesCommand(_game.Id, files)));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.GetGames(It.IsAny<IEnumerable<int>>()), Times.Never());

            Mocker.GetMock<IMoveGameFiles>()
                  .Verify(v => v.MoveGameFile(It.IsAny<GameFile>(), It.IsAny<Game>()), Times.Once());

            Mocker.GetMock<IMoveGameFiles>()
                  .Verify(v => v.MoveGameFile(_gameFiles[0], _game), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(_gameFiles[0]), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<RenameCompletedEvent>()), Times.Once());
        }

        [Test]
        public void should_skip_folder_based_gamefiles_in_rename()
        {
            // Create folder-based GameFiles (empty RelativePath)
            var folderGameFiles = Builder<GameFile>.CreateListOfSize(2)
                .All()
                .With(e => e.GameId = _game.Id)
                .With(e => e.RelativePath = string.Empty) // Folder-based
                .Build()
                .ToList();

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesByGame(_game.Id))
                .Returns(folderGameFiles);

            Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { 1, 2 }));

            // Should not attempt to move folder-based GameFiles
            Mocker.GetMock<IMoveGameFiles>()
                .Verify(v => v.MoveGameFile(It.IsAny<GameFile>(), _game), Times.Never());

            // Should not publish rename event since nothing was renamed
            Mocker.GetMock<IEventAggregator>()
                .Verify(v => v.PublishEvent(It.IsAny<GameRenamedEvent>()), Times.Never());
        }

        [Test]
        public void should_only_rename_file_based_gamefiles_when_mixed()
        {
            // Create mix of folder-based and file-based GameFiles
            var folderGameFile = Builder<GameFile>.CreateNew()
                .With(e => e.Id = 1)
                .With(e => e.GameId = _game.Id)
                .With(e => e.RelativePath = string.Empty) // Folder-based
                .Build();

            var fileGameFile = Builder<GameFile>.CreateNew()
                .With(e => e.Id = 2)
                .With(e => e.GameId = _game.Id)
                .With(e => e.RelativePath = "game.exe") // File-based
                .Build();

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesByGame(_game.Id))
                .Returns(new List<GameFile> { folderGameFile, fileGameFile });

            Mocker.GetMock<IMoveGameFiles>()
                .Setup(s => s.MoveGameFile(fileGameFile, _game));

            Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { 1, 2 }));

            // Should only move the file-based GameFile
            Mocker.GetMock<IMoveGameFiles>()
                .Verify(v => v.MoveGameFile(fileGameFile, _game), Times.Once());

            // Should not move the folder-based GameFile
            Mocker.GetMock<IMoveGameFiles>()
                .Verify(v => v.MoveGameFile(folderGameFile, _game), Times.Never());
        }

        [Test]
        public void should_not_preview_extensionless_gamefile_that_is_not_a_folder_on_disk()
        {
            var file = Builder<GameFile>.CreateNew()
                .With(e => e.Id = 3)
                .With(e => e.GameId = _game.Id)
                .With(e => e.RelativePath = "Updates/missing-unit") // Sentry 7874915897
                .Build();

            Mocker.GetMock<IGameService>()
                .Setup(s => s.FindGames(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<Game> { _game });

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesByGames(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<GameFile> { file });

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(It.IsAny<string>()))
                .Returns(false);

            List<RenameGameFilePreview> previews = null;

            Assert.DoesNotThrow(() => previews = Subject.GetRenamePreviews(new List<int> { _game.Id }));

            previews.Should().BeEmpty();

            Mocker.GetMock<IBuildFileNames>()
                .Verify(v => v.BuildFilePath(It.IsAny<Game>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_skip_extensionless_gamefile_in_rename()
        {
            var file = Builder<GameFile>.CreateNew()
                .With(e => e.Id = 3)
                .With(e => e.GameId = _game.Id)
                .With(e => e.RelativePath = "Updates/missing-unit")
                .Build();

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesByGame(_game.Id))
                .Returns(new List<GameFile> { file });

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(It.IsAny<string>()))
                .Returns(false);

            Subject.Execute(new RenameFilesCommand(_game.Id, new List<int> { 3 }));

            Mocker.GetMock<IMoveGameFiles>()
                .Verify(v => v.MoveGameFile(It.IsAny<GameFile>(), It.IsAny<Game>()), Times.Never());
        }

        [Test]
        public void should_warn_and_skip_gamefile_missing_on_disk_in_rename()
        {
            GivenGameFiles();
            GivenMovedFiles();

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FileExists(It.IsAny<string>()))
                .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(It.IsAny<string>()))
                .Returns(false);

            Subject.Execute(new RenameFilesCommand(_game.Id, _gameFiles.Select(f => f.Id).ToList()));

            Mocker.GetMock<IMoveGameFiles>()
                .Verify(v => v.MoveGameFile(It.IsAny<GameFile>(), It.IsAny<Game>()), Times.Never());

            Mocker.GetMock<IEventAggregator>()
                .Verify(v => v.PublishEvent(It.IsAny<GameRenamedEvent>()), Times.Never());

            ExceptionVerification.ExpectedWarns(_gameFiles.Count);
        }

        [Test]
        public void should_not_preview_gamefile_missing_on_disk()
        {
            Mocker.GetMock<IGameService>()
                .Setup(s => s.FindGames(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<Game> { _game });

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesByGames(It.IsAny<IEnumerable<int>>()))
                .Returns(_gameFiles);

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FileExists(It.IsAny<string>()))
                .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(It.IsAny<string>()))
                .Returns(false);

            Subject.GetRenamePreviews(new List<int> { _game.Id }).Should().BeEmpty();

            Mocker.GetMock<IBuildFileNames>()
                .Verify(v => v.BuildFilePath(It.IsAny<Game>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never());
        }
    }
}
