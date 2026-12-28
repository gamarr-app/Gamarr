using System;
using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Download
{
    [TestFixture]
    public class ImportedDownloadFileDeletionFixture : CoreTest<ImportedDownloadFileDeletion>
    {
        private Game _game;
        private GameFile _gameFile;

        [SetUp]
        public void Setup()
        {
            _game = new Game { Id = 3 };
            _gameFile = new GameFile { Id = 12 };

            var withFile = new GameHistory { GameId = 3 };
            withFile.Data.Add("FileId", "12");

            var withoutFile = new GameHistory { GameId = 3 };

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", GameHistoryEventType.DownloadFolderImported))
                  .Returns(new List<GameHistory> { withoutFile, withFile });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetGame(12))
                  .Returns(_gameFile);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(3))
                  .Returns(_game);
        }

        [Test]
        public void should_delete_only_the_files_imported_from_the_download()
        {
            Subject.DeleteImportedFiles("dl-1");

            Mocker.GetMock<IDeleteMediaFiles>()
                  .Verify(v => v.DeleteGameFile(_game, _gameFile), Times.Once());

            Mocker.GetMock<IDeleteMediaFiles>()
                  .Verify(v => v.DeleteGameFile(It.IsAny<Game>(), It.IsAny<GameFile>()), Times.Once());
        }

        [Test]
        public void should_not_throw_when_a_file_cannot_be_deleted()
        {
            Mocker.GetMock<IDeleteMediaFiles>()
                  .Setup(s => s.DeleteGameFile(_game, _gameFile))
                  .Throws(new InvalidOperationException("gone"));

            Subject.DeleteImportedFiles("dl-1");

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
