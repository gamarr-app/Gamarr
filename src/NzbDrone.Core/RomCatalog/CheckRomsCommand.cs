using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.RomCatalog
{
    /// <summary>
    /// Compares every game file on a platform with a loaded No-Intro catalog
    /// against that catalog. Only ever started by the user: the first run reads
    /// the whole ROM library.
    /// </summary>
    public class CheckRomsCommand : Command
    {
        public override bool SendUpdatesToClient => true;
        public override bool IsTypeExclusive => true;
        public override bool IsLongRunning => true;

        // Deliberately not RequiresDiskAccess: the check only reads, and holding
        // that lock would stop completed downloads being imported for as long as
        // the library takes to hash.
    }
}
