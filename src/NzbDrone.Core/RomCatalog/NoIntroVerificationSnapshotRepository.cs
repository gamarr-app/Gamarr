using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.RomCatalog
{
    public class NoIntroVerificationSnapshotRepository : BasicRepository<NoIntroVerificationSnapshot>
    {
        public NoIntroVerificationSnapshotRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }
    }
}
