using System;
using NzbDrone.Core.Download;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.History
{
    /// <summary>
    /// The history row of a grab that failed on its way to the download client.
    /// </summary>
    internal static class GrabFailedHistory
    {
        public static GameHistory Create(GameGrabFailedEvent message)
        {
            var history = new GameHistory
            {
                EventType = GameHistoryEventType.GrabFailed,
                Date = DateTime.UtcNow,
                Quality = message.Game.ParsedGameInfo?.Quality ?? new QualityModel(),
                Languages = message.Game.Languages,
                SourceTitle = message.Game.Release.Title,
                GameId = message.Game.Game.Id
            };

            // The reason is the whole point of the row: without it this says no more than the
            // log line it replaces. TorrentClientBase now folds the indexer's own response body
            // into that message, so this carries the downstream cause rather than pointing at
            // a log.
            history.Data.Add("Message", message.Reason);
            history.Data.Add("Indexer", message.Game.Release.Indexer);
            history.Data.Add("IndexerId", message.Game.Release.IndexerId.ToString());
            history.Data.Add("Guid", message.Game.Release.Guid);
            history.Data.Add("Size", message.Game.Release.Size.ToString());
            history.Data.Add("DownloadUrl", message.Game.Release.DownloadUrl);
            history.Data.Add("Protocol", ((int)message.Game.Release.DownloadProtocol).ToString());
            history.Data.Add("PublishedDate", message.Game.Release.PublishDate.ToUniversalTime().ToString("s") + "Z");

            return history;
        }
    }
}
