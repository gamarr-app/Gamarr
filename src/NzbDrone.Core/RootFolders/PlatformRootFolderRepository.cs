using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.RootFolders
{
    public interface IPlatformRootFolderRepository : IBasicRepository<PlatformRootFolder>
    {
    }

    public class PlatformRootFolderRepository : BasicRepository<PlatformRootFolder>, IPlatformRootFolderRepository
    {
        public PlatformRootFolderRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        protected override bool PublishModelEvents => true;
    }
}
