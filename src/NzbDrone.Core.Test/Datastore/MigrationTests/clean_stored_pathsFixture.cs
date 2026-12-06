using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.MigrationTests
{
    [TestFixture]
    public class clean_stored_pathsFixture : MigrationTest<clean_stored_paths>
    {
        [Test]
        public void should_clean_doubled_separators_and_leave_normal_paths_alone()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                m.Insert.IntoTable("Games").Row(new
                {
                    Path = "/media/roms/Switch 2//Zelda",
                    Monitored = true,
                    QualityProfileId = 1,
                    GameFileId = 0,
                    MinimumAvailability = 4,
                    GameMetadataId = 1
                });

                m.Insert.IntoTable("Games").Row(new
                {
                    Path = "/media/roms/Switch 2/Mario",
                    Monitored = true,
                    QualityProfileId = 1,
                    GameFileId = 0,
                    MinimumAvailability = 4,
                    GameMetadataId = 2
                });

                m.Insert.IntoTable("RootFolders").Row(new { Path = "/media/roms/Switch 2//" });
            });

            db.QuerySingle<string>("SELECT \"Path\" FROM \"Games\" WHERE \"GameMetadataId\" = 1").Should().Be("/media/roms/Switch 2/Zelda");
            db.QuerySingle<string>("SELECT \"Path\" FROM \"Games\" WHERE \"GameMetadataId\" = 2").Should().Be("/media/roms/Switch 2/Mario");

            // Root folders are matched raw elsewhere, so they stay as stored.
            db.QuerySingle<string>("SELECT \"Path\" FROM \"RootFolders\"").Should().Be("/media/roms/Switch 2//");
        }
    }
}
