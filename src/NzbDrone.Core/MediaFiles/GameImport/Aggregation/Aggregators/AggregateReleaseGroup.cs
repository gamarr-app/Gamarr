using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Aggregation.Aggregators
{
    public class AggregateReleaseGroup : IAggregateLocalGame
    {
        // After AggregateReleaseInfo and AggregateGame, which GrabTitle is read from.
        public int Order => 2;

        public LocalGame Aggregate(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            // A search result's group is parsed from the indexer title, so the same title
            // names the group here too: a torrent called "group-game" parses to "game" (#298).
            var releaseGroup = localGame.GrabTitle.IsNullOrWhiteSpace()
                ? null
                : Parser.Parser.ParseGameTitle(localGame.GrabTitle)?.ReleaseGroup;

            if (releaseGroup.IsNullOrWhiteSpace())
            {
                releaseGroup = localGame.DownloadClientGameInfo?.ReleaseGroup;
            }

            if (releaseGroup.IsNullOrWhiteSpace())
            {
                releaseGroup = localGame.FolderGameInfo?.ReleaseGroup;
            }

            if (releaseGroup.IsNullOrWhiteSpace())
            {
                releaseGroup = localGame.FileGameInfo?.ReleaseGroup;
            }

            localGame.ReleaseGroup = releaseGroup;

            return localGame;
        }
    }
}
