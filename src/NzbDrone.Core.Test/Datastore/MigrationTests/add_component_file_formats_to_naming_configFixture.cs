using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.MigrationTests
{
    [TestFixture]
    public class add_component_file_formats_to_naming_configFixture : MigrationTest<add_component_file_formats_to_naming_config>
    {
        [Test]
        public void should_default_both_formats_to_blank_on_an_existing_row()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
            });

            db.Execute("INSERT INTO \"NamingConfig\" (\"RenameGames\", \"ReplaceIllegalCharacters\", \"ColonReplacementFormat\", \"StandardGameFormat\", \"GameFolderFormat\") VALUES (1, 1, 4, '{Game Title}', '{Game Title}')");

            db.QuerySingle<string>("SELECT \"UpdateFileFormat\" FROM \"NamingConfig\"").Should().BeEmpty();
            db.QuerySingle<string>("SELECT \"DlcFileFormat\" FROM \"NamingConfig\"").Should().BeEmpty();
        }
    }
}
