using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(23)]
    public class add_game_compatibility : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            // Null until the game's next metadata refresh asks for it
            Alter.Table("GameMetadata")
                 .AddColumn("Compatibility").AsString().Nullable();
        }
    }
}
