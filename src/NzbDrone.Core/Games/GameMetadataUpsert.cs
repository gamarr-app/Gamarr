using System.Collections.Generic;
using System.Linq;
using NLog;

namespace NzbDrone.Core.Games
{
    // What GameMetadataRepository.UpsertMany does that Radarr's does not
    internal static class GameMetadataUpsert
    {
        public static List<GameMetadata> WithTitle(List<GameMetadata> metadatas, Logger logger)
        {
            // Defense in depth: GameMetadata.Title is NOT NULL in the
            // database. Every known caller (import list mapping, add-game,
            // collection refresh) should already filter out title-less
            // entries before getting here, but one bad row in a batch Insert
            // throws and silently drops the entire batch - so guard here too
            // rather than trust every call site forever.
            var usableMetadatas = new List<GameMetadata>();

            foreach (var metadata in metadatas)
            {
                if (string.IsNullOrWhiteSpace(metadata.Title))
                {
                    logger.Warn("Skipping game metadata with no title (IgdbId: {0}, SteamAppId: {1}, RawgId: {2})", metadata.IgdbId, metadata.SteamAppId, metadata.RawgId);
                    continue;
                }

                usableMetadatas.Add(metadata);
            }

            return usableMetadatas;
        }

        // The stored row this entry updates, or null for a new one
        public static GameMetadata StoredRow(GameMetadata metadata, List<GameMetadata> existingByRowId, List<GameMetadata> existingBySteamId, List<GameMetadata> existingByIgdbId, List<GameMetadata> existingByRawgId)
        {
            GameMetadata existingMetadata = null;

            // A row that is already stored is updated in place. Matching
            // it by external id instead would pick another row of the same
            // title (one per platform, #150) or, once an id changes, miss
            // it and insert a second copy.
            if (metadata.Id > 0)
            {
                existingMetadata = existingByRowId.FirstOrDefault(x => x.Id == metadata.Id);
            }

            // Try to find by SteamAppId first (primary identifier).
            // FirstOrDefault: if duplicate rows ever share an id, matching
            // the first is recoverable; SingleOrDefault threw and wedged
            // every subsequent refresh permanently.
            if (existingMetadata == null && metadata.SteamAppId > 0)
            {
                existingMetadata = existingBySteamId.FirstOrDefault(x => x.SteamAppId == metadata.SteamAppId);
            }

            // Fall back to IgdbId if no Steam match and IgdbId is set
            if (existingMetadata == null && metadata.IgdbId > 0)
            {
                existingMetadata = existingByIgdbId.FirstOrDefault(x => x.IgdbId == metadata.IgdbId);
            }

            // A game found only on RAWG has neither id. It only matches
            // another RAWG-only row: a row that has a Steam or IGDB id is
            // a different record and would lose those ids if overwritten.
            if (existingMetadata == null && GameIdentity.IsRawgOnly(metadata))
            {
                existingMetadata = existingByRawgId.FirstOrDefault(x => x.RawgId == metadata.RawgId && GameIdentity.IsRawgOnly(x));
            }

            return existingMetadata;
        }
    }
}
