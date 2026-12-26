using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.RomCatalog
{
    public class NoIntroVerificationSetRepository : BasicRepository<NoIntroVerificationSet>
    {
        public NoIntroVerificationSetRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }
    }
}
