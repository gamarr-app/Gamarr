using System.Collections.Generic;
using System.Linq;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class UpdateRetentionServiceFixture : CoreTest<UpdateRetentionService>
    {
        private Game _game;
        private List<GameFile> _files;

        [SetUp]
        public void Setup()
        {
            _game = new Game { Id = 3, Title = "Hades", Path = @"C:\Games\Hades".AsOsAgnostic() };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.FindGame(_game.Id))
                  .Returns(_game);

            Mocker.GetMock<IConfigService>().SetupGet(s => s.UpdateRetentionCount).Returns(3);
            Mocker.GetMock<IConfigService>().SetupGet(s => s.UpdateRetentionKeepOnePerMajor).Returns(true);

            _files = new List<GameFile>();

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(_files);
        }

        private GameFile GivenUpdate(int id, string version, int componentId = 0)
        {
            var file = new GameFile
            {
                Id = id,
                GameId = _game.Id,
                RelativePath = $"Updates/v{version}",
                GameVersion = GameVersion.Parse(version),
                ComponentId = componentId
            };

            _files.Add(file);
            return file;
        }

        // One file of an update that is tracked per file (consoles):
        // Updates/<unit>/<name>.
        private GameFile GivenUpdateFile(int id, string unit, string name, string version, int componentId = 0)
        {
            var file = new GameFile
            {
                Id = id,
                GameId = _game.Id,
                RelativePath = $"Updates/{unit}/{name}",
                GameVersion = version == null ? null : GameVersion.Parse(version),
                ComponentId = componentId
            };

            _files.Add(file);
            return file;
        }

        private void GivenRetention(int count, bool keepOnePerMajor = false)
        {
            Mocker.GetMock<IConfigService>().SetupGet(s => s.UpdateRetentionCount).Returns(count);
            Mocker.GetMock<IConfigService>().SetupGet(s => s.UpdateRetentionKeepOnePerMajor).Returns(keepOnePerMajor);
        }

        private void GivenFileOnDisk(GameFile file)
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(System.IO.Path.Combine(_game.Path, file.RelativePath)))
                  .Returns(true);
        }

        private void WhenUpdateAdded()
        {
            Subject.Handle(new GameFileAddedEvent(_files.Last()));
        }

        [Test]
        public void should_keep_all_when_under_retention_count()
        {
            GivenUpdate(1, "1.1");
            GivenUpdate(2, "1.2");
            GivenUpdate(3, "1.3");

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_prune_oldest_beyond_retention_count()
        {
            GivenUpdate(1, "1.1");
            GivenUpdate(2, "1.2");
            GivenUpdate(3, "1.3");
            GivenUpdate(4, "1.4", componentId: 44);

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.Upgrade), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Once());
        }

        [Test]
        public void should_not_prune_an_updates_folder_the_import_did_not_write()
        {
            GivenRetention(1);

            GivenUpdate(1, "1.1").RelativePath = "updates/v1.1";
            GivenUpdate(2, "1.2");
            GivenUpdate(3, "1.3");

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 2), DeleteMediaFileReason.Upgrade), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Once());
        }

        [Test]
        public void should_keep_newest_of_each_major_version()
        {
            GivenUpdate(1, "1.9");
            GivenUpdate(2, "2.1");
            GivenUpdate(3, "2.2");
            GivenUpdate(4, "2.3");

            WhenUpdateAdded();

            // v1.9 is beyond the 3 newest but is the newest of major 1
            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_prune_older_updates_within_same_major()
        {
            GivenUpdate(1, "1.8");
            GivenUpdate(2, "1.9");
            GivenUpdate(3, "2.1");
            GivenUpdate(4, "2.2");
            GivenUpdate(5, "2.3");

            WhenUpdateAdded();

            // Keep: 2.3, 2.2, 2.1 (newest three) + 1.9 (newest of major 1).
            // Prune: 1.8.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.Upgrade), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Once());
        }

        [Test]
        public void should_delete_component_slot_and_recycle_folder_for_pruned_update()
        {
            GivenUpdate(1, "1.1", componentId: 11);
            GivenUpdate(2, "1.2");
            GivenUpdate(3, "1.3");
            GivenUpdate(4, "1.4");

            var prunedPath = System.IO.Path.Combine(_game.Path, "Updates/v1.1");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(prunedPath))
                  .Returns(true);

            WhenUpdateAdded();

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(s => s.DeleteFolder(prunedPath), Times.Once());

            Mocker.GetMock<IGameComponentRepository>()
                  .Verify(s => s.Delete(11), Times.Once());
        }

        [Test]
        public void should_recycle_a_pruned_update_stored_as_a_file()
        {
            // Where each file is tracked an update is Updates/<version>/<name>, a file, and
            // FolderExists is false for it.
            var stale = GivenUpdate(1, "1.1", componentId: 11);
            stale.RelativePath = "Updates/v1.1/patch.nsp";
            GivenUpdate(2, "1.2");
            GivenUpdate(3, "1.3");
            GivenUpdate(4, "1.4");

            var prunedPath = System.IO.Path.Combine(_game.Path, "Updates/v1.1/patch.nsp");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(prunedPath))
                  .Returns(true);

            WhenUpdateAdded();

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(s => s.DeleteFile(prunedPath, It.IsAny<string>()), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.Upgrade), Times.Once());

            Mocker.GetMock<IGameComponentRepository>()
                  .Verify(s => s.Delete(11), Times.Once());
        }

        [Test]
        public void should_keep_every_file_of_the_newest_update()
        {
            GivenRetention(1);

            GivenUpdateFile(1, "v1.1", "a.nsp", "1.1");
            GivenUpdateFile(2, "v1.1", "b.nsp", "1.1");
            GivenUpdateFile(3, "v1.2", "a.nsp", "1.2");
            GivenUpdateFile(4, "v1.2", "b.nsp", "1.2");

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 3 || f.Id == 4), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_recycle_every_file_of_a_stale_update()
        {
            GivenRetention(1);

            var first = GivenUpdateFile(1, "v1.1", "a.nsp", "1.1", componentId: 11);
            var second = GivenUpdateFile(2, "v1.1", "b.nsp", "1.1", componentId: 12);
            GivenUpdateFile(3, "v1.2", "a.nsp", "1.2", componentId: 13);
            GivenUpdateFile(4, "v1.2", "b.nsp", "1.2", componentId: 14);

            GivenFileOnDisk(first);
            GivenFileOnDisk(second);

            WhenUpdateAdded();

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(s => s.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Exactly(2));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 1 || f.Id == 2), DeleteMediaFileReason.Upgrade), Times.Exactly(2));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Exactly(2));

            Mocker.GetMock<IGameComponentRepository>()
                  .Verify(s => s.Delete(11), Times.Once());

            Mocker.GetMock<IGameComponentRepository>()
                  .Verify(s => s.Delete(12), Times.Once());

            Mocker.GetMock<IGameComponentRepository>()
                  .Verify(s => s.Delete(It.IsAny<int>()), Times.Exactly(2));
        }

        [Test]
        public void should_not_recycle_the_update_just_added_when_it_has_no_version()
        {
            GivenRetention(1);

            GivenUpdateFile(1, "v1.0", "a.nsp", "1.0");
            GivenUpdateFile(2, "v1.1", "a.nsp", "1.1");

            // Unversioned, so it ranks below the other two and the newest-N cut would
            // drop it, taking the files that were just imported with it.
            GivenUpdateFile(3, "pending", "a.nsp", null);
            GivenUpdateFile(4, "pending", "b.nsp", null);

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 3 || f.Id == 4), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.Upgrade), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Once());
        }

        [Test]
        public void should_rank_an_update_by_its_newest_file_when_its_files_disagree()
        {
            GivenRetention(1);

            // v1.5 holds a file that is only tagged 1.0 beside one tagged 1.5, so the
            // unit is as new as 1.5 and outranks v1.2.
            GivenUpdateFile(1, "v1.2", "a.nsp", "1.2");
            GivenUpdateFile(2, "v1.5", "a.nsp", "1.0");
            GivenUpdateFile(3, "v1.5", "b.nsp", "1.5");
            GivenUpdateFile(4, "v1.5", "c.nsp", null);

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.Upgrade), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Once());
        }

        [Test]
        public void should_keep_the_newest_update_of_each_major_as_a_whole()
        {
            GivenRetention(1, keepOnePerMajor: true);

            GivenUpdateFile(1, "v1.8", "a.nsp", "1.8");
            GivenUpdateFile(2, "v1.9", "a.nsp", "1.9");
            GivenUpdateFile(3, "v1.9", "b.nsp", "1.9");
            GivenUpdateFile(4, "v2.0", "a.nsp", "2.0");

            WhenUpdateAdded();

            // v2.0 is newest overall and v1.9 is the newest of major 1, both whole;
            // only v1.8 goes.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.Upgrade), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Once());
        }

        [Test]
        public void should_keep_the_row_of_a_pruned_update_that_could_not_be_recycled()
        {
            GivenUpdate(1, "1.1", componentId: 11);
            GivenUpdate(2, "1.2");
            GivenUpdate(3, "1.3");
            GivenUpdate(4, "1.4");

            var prunedPath = System.IO.Path.Combine(_game.Path, "Updates/v1.1");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(prunedPath))
                  .Returns(true);

            Mocker.GetMock<IRecycleBinProvider>()
                  .Setup(s => s.DeleteFolder(prunedPath))
                  .Throws(new System.IO.IOException("in use"));

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IGameComponentRepository>()
                  .Verify(s => s.Delete(It.IsAny<int>()), Times.Never());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_keep_everything_when_retention_disabled()
        {
            Mocker.GetMock<IConfigService>().SetupGet(s => s.UpdateRetentionCount).Returns(0);

            GivenUpdate(1, "1.1");
            GivenUpdate(2, "1.2");
            GivenUpdate(3, "1.3");
            GivenUpdate(4, "1.4");

            WhenUpdateAdded();

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_ignore_non_update_files()
        {
            var baseFile = new GameFile { Id = 9, GameId = _game.Id, RelativePath = string.Empty };

            Subject.Handle(new GameFileAddedEvent(baseFile));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(s => s.GetFilesByGame(It.IsAny<int>()), Times.Never());
        }
    }
}
