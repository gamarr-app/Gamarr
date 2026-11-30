using System;
using System.Collections.Generic;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Games;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.History
{
    public class GameHistory : ModelBase
    {
        public const string DOWNLOAD_CLIENT = "downloadClient";
        public const string GAME_MATCH_TYPE = "gameMatchType";
        public const string RELEASE_SOURCE = "releaseSource";
        public const string RELEASE_GROUP = "releaseGroup";
        public const string SIZE = "size";
        public const string INDEXER = "indexer";
        public const string COMPONENT_ID = "componentId";

        public GameHistory()
        {
            Data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public int GameId { get; set; }
        public string SourceTitle { get; set; }
        public QualityModel Quality { get; set; }
        public DateTime Date { get; set; }
        public Game Game { get; set; }
        public GameHistoryEventType EventType { get; set; }
        public Dictionary<string, string> Data { get; set; }
        public List<Language> Languages { get; set; }

        public string DownloadId { get; set; }
    }

    public enum GameHistoryEventType
    {
        Unknown = 0,
        Grabbed = 1,

        // SeriesFolderImported = 2, // deprecated
        DownloadFolderImported = 3,
        DownloadFailed = 4,

        // EpisodeFileDeleted = 5, // deprecated
        GameFileDeleted = 6,
        GameFolderImported = 7, // not used yet
        GameFileRenamed = 8,
        DownloadIgnored = 9,

        // Distinct from DownloadFailed, which means a download the client had already accepted
        // went on to fail. This one never reached the client at all.
        GrabFailed = 10
    }
}
