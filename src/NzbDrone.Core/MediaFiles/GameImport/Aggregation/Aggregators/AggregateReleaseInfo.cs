using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.History;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Aggregation.Aggregators
{
    public class AggregateReleaseInfo : IAggregateLocalGame
    {
        public int Order => 1;

        private readonly IHistoryService _historyService;

        private readonly IGameComponentService _componentService;

        public AggregateReleaseInfo(IHistoryService historyService, IGameComponentService componentService)
        {
            _historyService = historyService;
            _componentService = componentService;
        }

        public LocalGame Aggregate(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            if (downloadClientItem == null)
            {
                return localGame;
            }

            var grabbedHistories = _historyService.FindByDownloadId(downloadClientItem.DownloadId)
                .Where(h => h.EventType == GameHistoryEventType.Grabbed)
                .ToList();

            if (grabbedHistories.Empty())
            {
                return localGame;
            }

            localGame.Release = new GrabbedReleaseInfo(grabbedHistories);

            if (localGame.Release.ComponentId.HasValue)
            {
                // The component can have been removed since the grab; then the
                // title reading is all there is.
                localGame.Release.ComponentType = _componentService.GetByGame(localGame.Game?.Id ?? 0)
                    ?.FirstOrDefault(c => c.Id == localGame.Release.ComponentId.Value)?.ComponentType;
            }

            return localGame;
        }
    }
}
