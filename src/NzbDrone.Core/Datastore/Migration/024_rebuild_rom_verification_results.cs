using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    // Migration 8 laid out tables for a verification flow that was never wired
    // up, so they are empty on every install. Results are now one row per game
    // file.
    //
    // DROP IF EXISTS because an install can have a migration recorded without
    // its tables (see 19), and a drop that fails stops the application starting.
    [Migration(24)]
    public class rebuild_rom_verification_results : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Execute.Sql("DROP TABLE IF EXISTS \"NoIntroVerificationSets\"");
            Execute.Sql("DROP TABLE IF EXISTS \"NoIntroVerificationSnapshots\"");
            Execute.Sql("DROP TABLE IF EXISTS \"NoIntroVerificationResults\"");
            Execute.Sql("DROP TABLE IF EXISTS \"NoIntroSystemMappings\"");

            Create.TableForModel("NoIntroVerificationResults")
                  .WithColumn("GameFileId").AsInt32().NotNullable().Unique()
                  .WithColumn("RelativePath").AsString().NotNullable()
                  .WithColumn("Status").AsInt32().NotNullable()
                  .WithColumn("Reason").AsInt32().NotNullable()
                  .WithColumn("ExpectedFileName").AsString().Nullable()
                  .WithColumn("IsDuplicate").AsBoolean().NotNullable()
                  .WithColumn("CheckedAt").AsDateTime().NotNullable();

            // A triplet stored for a .zip describes the archive, not the ROM
            // inside it, which is what the catalogs list. Drop those so they are
            // computed again from the ROM.
            Execute.Sql("DELETE FROM \"GameFileHashes\" WHERE \"GameFileId\" IN (SELECT \"Id\" FROM \"GameFiles\" WHERE LOWER(\"RelativePath\") LIKE '%.zip')");
        }
    }
}
