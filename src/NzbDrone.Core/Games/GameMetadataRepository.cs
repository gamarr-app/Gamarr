using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Games
{
    public interface IGameMetadataRepository : IBasicRepository<GameMetadata>
    {
        GameMetadata FindByIgdbId(int igdbId);
        List<GameMetadata> FindById(List<int> igdbIds);
        List<GameMetadata> FindBySteamAppIds(List<int> steamAppIds);
        List<GameMetadata> GetGamesWithCollections();
        List<GameMetadata> GetGamesByCollectionIgdbId(int collectionId);
        bool UpsertMany(List<GameMetadata> metadatas);
    }

    public class GameMetadataRepository : BasicRepository<GameMetadata>, IGameMetadataRepository
    {
        private readonly Logger _logger;

        public GameMetadataRepository(IMainDatabase database, IEventAggregator eventAggregator, Logger logger)
            : base(database, eventAggregator)
        {
            _logger = logger;
        }

        public GameMetadata FindByIgdbId(int igdbId)
        {
            return Query(x => x.IgdbId == igdbId).FirstOrDefault();
        }

        public List<GameMetadata> FindById(List<int> igdbIds)
        {
            return Query(x => Enumerable.Contains(igdbIds, x.IgdbId));
        }

        public List<GameMetadata> GetGamesWithCollections()
        {
            return Query(x => x.CollectionIgdbId > 0);
        }

        public List<GameMetadata> GetGamesByCollectionIgdbId(int collectionId)
        {
            return Query(x => x.CollectionIgdbId == collectionId);
        }

        public bool UpsertMany(List<GameMetadata> metadatas)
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
                    _logger.Warn("Skipping game metadata with no title (IgdbId: {0}, SteamAppId: {1}, RawgId: {2})", metadata.IgdbId, metadata.SteamAppId, metadata.RawgId);
                    continue;
                }

                usableMetadatas.Add(metadata);
            }

            metadatas = usableMetadatas;

            var updateList = new List<GameMetadata>();
            var addList = new List<GameMetadata>();
            var upToDateCount = 0;

            // Get existing metadata - the row's own Id for rows already stored
            // (a refresh), then SteamAppId, IgdbId, and for a game found only
            // on RAWG its RawgId
            var rowIds = metadatas.Where(x => x.Id > 0).Select(x => x.Id).ToList();
            var steamAppIds = metadatas.Where(x => x.SteamAppId > 0).Select(x => x.SteamAppId).ToList();
            var igdbIds = metadatas.Where(x => x.IgdbId > 0).Select(x => x.IgdbId).ToList();
            var rawgIds = metadatas.Where(x => GameIdentity.IsRawgOnly(x)).Select(x => x.RawgId).ToList();

            var existingByRowId = rowIds.Any() ? FindByRowIds(rowIds) : new List<GameMetadata>();
            var existingBySteamId = steamAppIds.Any() ? FindBySteamAppIds(steamAppIds) : new List<GameMetadata>();
            var existingByIgdbId = igdbIds.Any() ? FindById(igdbIds) : new List<GameMetadata>();
            var existingByRawgId = rawgIds.Any() ? FindByRawgIds(rawgIds) : new List<GameMetadata>();

            foreach (var metadata in metadatas)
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

                if (existingMetadata != null)
                {
                    metadata.UseDbFieldsFrom(existingMetadata);

                    if (!metadata.Equals(existingMetadata))
                    {
                        updateList.Add(metadata);
                    }
                    else
                    {
                        upToDateCount++;
                    }
                }
                else
                {
                    addList.Add(metadata);
                }
            }

            UpdateMany(updateList);
            InsertMany(addList);

            _logger.Debug("{0} game metadata up to date; Updating {1}, Adding {2} entries.", upToDateCount, updateList.Count, addList.Count);

            return updateList.Count > 0 || addList.Count > 0;
        }

        public List<GameMetadata> FindBySteamAppIds(List<int> steamAppIds)
        {
            return Query(x => Enumerable.Contains(steamAppIds, x.SteamAppId));
        }

        private List<GameMetadata> FindByRowIds(List<int> ids)
        {
            return Query(x => Enumerable.Contains(ids, x.Id));
        }

        private List<GameMetadata> FindByRawgIds(List<int> rawgIds)
        {
            return Query(x => Enumerable.Contains(rawgIds, x.RawgId));
        }
    }
}
