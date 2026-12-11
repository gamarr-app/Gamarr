using System;
using System.Data;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.MigrationTests
{
    [TestFixture]
    public class add_game_file_grab_titleFixture : MigrationTest<add_game_file_grab_title>
    {
        private const int Grabbed = 1;
        private const int DownloadFolderImported = 3;

        private const string P2PTitle = "Metaphor.ReFantazio-voices38 (2024) [Windows / Multi-Language / P2P Release]";
        private const string HomeRipTitle = "Metaphor: ReFantazio (2024) [Windows / Multi-Language / Home Rip]";

        private static void AddFile(add_game_file_grab_title m, int id, int gameId)
        {
            m.Insert.IntoTable("GameFiles").Row(new
            {
                Id = id,
                GameId = gameId,
                Quality = "{}",
                Size = 1000L,
                DateAdded = DateTime.UtcNow,
                SceneName = "voices38-metaphor",
                Languages = "[]",
                IndexerFlags = 0
            });
        }

        private static void AddHistory(add_game_file_grab_title m, int eventType, int gameId, string downloadId, string sourceTitle, string data = "{}")
        {
            m.Insert.IntoTable("History").Row(new
            {
                SourceTitle = sourceTitle,
                Date = DateTime.UtcNow,
                Quality = "{}",
                Data = data,
                EventType = eventType,
                DownloadId = downloadId,
                GameId = gameId,
                Languages = "[]"
            });
        }

        private static string GrabTitleOf(IDbConnection db, int fileId)
        {
            return db.QuerySingle<string>($"SELECT \"GrabTitle\" FROM \"GameFiles\" WHERE \"Id\" = {fileId}");
        }

        [Test]
        public void should_give_an_imported_file_the_title_of_the_grab_of_its_download()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);

                AddHistory(m, Grabbed, 10, "ABCDEF", P2PTitle);
                AddHistory(m, DownloadFolderImported, 10, "ABCDEF", "voices38-metaphor", "{\"fileId\":\"1\",\"droppedPath\":\"/downloads/voices38-metaphor\"}");
            });

            GrabTitleOf(db, 1).Should().Be(P2PTitle);
        }

        [Test]
        public void should_use_the_latest_grab_made_before_the_import()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);

                AddHistory(m, Grabbed, 10, "ABCDEF", HomeRipTitle);
                AddHistory(m, Grabbed, 10, "ABCDEF", P2PTitle);
                AddHistory(m, DownloadFolderImported, 10, "ABCDEF", "voices38-metaphor", "{\"fileId\":\"1\"}");

                // A grab of the same download after the import is not what the file came from.
                AddHistory(m, Grabbed, 10, "ABCDEF", "Some.Later.Grab-GRP");
            });

            GrabTitleOf(db, 1).Should().Be(P2PTitle);
        }

        [Test]
        public void should_match_the_download_id_regardless_of_case()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);

                AddHistory(m, Grabbed, 10, "ABCDEF", P2PTitle);
                AddHistory(m, DownloadFolderImported, 10, "abcdef", "voices38-metaphor", "{\"FileId\":\"1\"}");
            });

            GrabTitleOf(db, 1).Should().Be(P2PTitle);
        }

        [Test]
        public void should_not_use_a_grab_of_the_same_download_for_another_game()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);

                AddHistory(m, Grabbed, 11, "ABCDEF", P2PTitle);
                AddHistory(m, DownloadFolderImported, 10, "ABCDEF", "voices38-metaphor", "{\"fileId\":\"1\"}");
            });

            GrabTitleOf(db, 1).Should().BeNull();
        }

        [Test]
        public void should_leave_a_file_with_no_grab_in_history_alone()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);

                AddHistory(m, DownloadFolderImported, 10, "ABCDEF", "voices38-metaphor", "{\"fileId\":\"1\"}");
            });

            GrabTitleOf(db, 1).Should().BeNull();
        }

        [Test]
        public void should_leave_a_file_alone_when_the_import_event_names_no_file()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);

                AddHistory(m, Grabbed, 10, "ABCDEF", P2PTitle);
                AddHistory(m, DownloadFolderImported, 10, "ABCDEF", "voices38-metaphor", "{\"droppedPath\":\"/downloads/voices38-metaphor\"}");
            });

            GrabTitleOf(db, 1).Should().BeNull();
        }

        [Test]
        public void should_not_fail_on_an_import_event_whose_data_is_not_json()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);

                AddHistory(m, Grabbed, 10, "ABCDEF", P2PTitle);
                AddHistory(m, DownloadFolderImported, 10, "ABCDEF", "voices38-metaphor", "not json");
            });

            GrabTitleOf(db, 1).Should().BeNull();
        }

        [Test]
        public void should_only_title_the_file_each_import_created()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                AddFile(m, 1, 10);
                AddFile(m, 2, 10);

                AddHistory(m, Grabbed, 10, "ABCDEF", HomeRipTitle);
                AddHistory(m, DownloadFolderImported, 10, "ABCDEF", "first", "{\"fileId\":\"1\"}");
                AddHistory(m, Grabbed, 10, "123456", P2PTitle);
                AddHistory(m, DownloadFolderImported, 10, "123456", "second", "{\"fileId\":\"2\"}");
            });

            GrabTitleOf(db, 1).Should().Be(HomeRipTitle);
            GrabTitleOf(db, 2).Should().Be(P2PTitle);
        }
    }
}
