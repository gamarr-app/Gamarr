using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.History;

namespace NzbDrone.Core.Parser.Model
{
    public class GrabbedReleaseInfo
    {
        public string Title { get; set; }
        public string Indexer { get; set; }
        public long Size { get; set; }
        public IndexerFlags IndexerFlags { get; set; }

        public List<int> GameIds { get; set; }

        // The component slot the release was searched for (history data), and
        // its kind once the import has looked it up. Authoritative over any
        // reading of the release or file name.
        public int? ComponentId { get; set; }
        public Games.Components.GameComponentType? ComponentType { get; set; }

        public GrabbedReleaseInfo(List<GameHistory> grabbedHistories)
        {
            var grabbedHistory = grabbedHistories.MaxBy(h => h.Date);
            var gameIds = grabbedHistories.Select(h => h.GameId).Distinct().ToList();

            grabbedHistory.Data.TryGetValue("indexer", out var indexer);
            grabbedHistory.Data.TryGetValue("size", out var sizeString);
            Enum.TryParse(grabbedHistory.Data.GetValueOrDefault("indexerFlags"), out IndexerFlags indexerFlags);
            long.TryParse(sizeString, out var size);

            Title = grabbedHistory.SourceTitle;
            Indexer = indexer;
            Size = size;
            IndexerFlags = indexerFlags;
            GameIds = gameIds;

            if (int.TryParse(grabbedHistory.Data.GetValueOrDefault(GameHistory.COMPONENT_ID), out var componentId) && componentId > 0)
            {
                ComponentId = componentId;
            }
        }

        /// <summary>
        /// The title the release was grabbed as, for a file imported to the given
        /// game. Only a download grabbed for that one game says what its file is:
        /// when the same download was grabbed for several games, or for another
        /// one, the title describes something other than this file and nothing is
        /// returned, which leaves the file scored on its own names.
        /// </summary>
        public string GetTitleForGame(int gameId)
        {
            if (gameId <= 0 || Title.IsNullOrWhiteSpace() || GameIds == null || GameIds.Count != 1 || GameIds[0] != gameId)
            {
                return null;
            }

            return Title;
        }
    }
}
