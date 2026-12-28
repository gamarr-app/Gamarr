using DryIoc;
using NzbDrone.Common.Http.Dispatchers;
using NzbDrone.Core.Http;
using NzbDrone.Core.MetadataSource;

namespace NzbDrone.Host
{
    public static class GamarrServices
    {
        // The services that replace the ones found by scanning the assemblies.
        public static IContainer AddGamarrServices(this IContainer container)
        {
            // Register MockHttpDispatcher to wrap ManagedHttpDispatcher for mock metadata support
            container.Register<IHttpDispatcher, MockHttpDispatcher>(ifAlreadyRegistered: IfAlreadyRegistered.Replace);

            // Register AggregateGameInfoProxy to use both RAWG and IGDB
            container.Register<ISearchForNewGame, AggregateGameInfoProxy>(ifAlreadyRegistered: IfAlreadyRegistered.Replace);
            container.Register<IProvideGameInfo, AggregateGameInfoProxy>(ifAlreadyRegistered: IfAlreadyRegistered.Replace);

            return container;
        }
    }
}
