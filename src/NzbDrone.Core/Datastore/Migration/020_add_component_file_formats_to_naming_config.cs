using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(20)]
    public class add_component_file_formats_to_naming_config : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            // Blank = name update/DLC files with the standard game format, which
            // is what every existing install does today (#271), so the upgrade
            // changes no file name.
            Alter.Table("NamingConfig")
                 .AddColumn("UpdateFileFormat").AsString().NotNullable().WithDefaultValue(string.Empty)
                 .AddColumn("DlcFileFormat").AsString().NotNullable().WithDefaultValue(string.Empty);
        }
    }
}
