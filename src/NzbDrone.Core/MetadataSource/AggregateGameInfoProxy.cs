using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Collections;
using NzbDrone.Core.Http;
using NzbDrone.Core.MetadataSource.IGDB;
using NzbDrone.Core.MetadataSource.RAWG;
using NzbDrone.Core.MetadataSource.Steam;

namespace NzbDrone.Core.MetadataSource
{
    /// <summary>
    /// Aggregates game metadata from multiple sources (Steam, RAWG, and IGDB).
    /// Steam works out of the box (no API key required!).
    /// RAWG and IGDB provide additional coverage with API keys.
    /// </summary>
    public class AggregateGameInfoProxy : IProvideGameInfo, ISearchForNewGame
    {
        private static readonly TimeSpan SearchCacheLifetime = TimeSpan.FromMinutes(5);

        private readonly SteamStoreProxy _steamProxy;
        private readonly RawgProxy _rawgProxy;
        private readonly IgdbProxy _igdbProxy;
        private readonly IConfigService _configService;
        private readonly Logger _logger;
        private readonly bool _mockEnabled;
        private readonly ICached<List<Game>> _searchCache;

        public AggregateGameInfoProxy(
            SteamStoreProxy steamProxy,
            RawgProxy rawgProxy,
            IgdbProxy igdbProxy,
            IConfigService configService,
            ICacheManager cacheManager,
            Logger logger)
        {
            _steamProxy = steamProxy;
            _rawgProxy = rawgProxy;
            _igdbProxy = igdbProxy;
            _configService = configService;
            _logger = logger;
            _mockEnabled = MockMetadata.IsEnabled();
            _searchCache = cacheManager.GetCache<List<Game>>(GetType(), "search");

            if (_mockEnabled)
            {
                _logger.Info("AggregateGameInfoProxy: Mock mode enabled, will delegate directly to IGDB proxy");
            }
        }

        // Steam works out of the box - no credentials needed!
        private bool HasRawgCredentials => !string.IsNullOrEmpty(_configService.RawgApiKey);
        private bool HasIgdbCredentials => _mockEnabled ||
                                           (!string.IsNullOrEmpty(_configService.IgdbClientId) &&
                                            !string.IsNullOrEmpty(_configService.IgdbClientSecret));

        public GameMetadata GetGameInfoByIgdbId(int igdbId)
        {
            if (!HasIgdbCredentials)
            {
                _logger.Warn("IGDB credentials not configured, cannot fetch game info for IGDB ID {0}", igdbId);
                return null;
            }

            try
            {
                var result = _igdbProxy.GetGameInfoByIgdbId(igdbId);
                if (result != null)
                {
                    _logger.Debug("Got game info from IGDB for IGDB ID {0}", igdbId);
                    return result;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to get game info from IGDB for IGDB ID {0}", igdbId);
            }

            return null;
        }

        /// <summary>
        /// Get game info by RAWG ID, for games found only on RAWG (no IGDB or
        /// Steam id). Returns null, and never throws, when the RAWG key is not
        /// set or RAWG fails or doesn't know the id: callers treat null as
        /// "could not look it up", not as "the game was removed".
        /// </summary>
        public GameMetadata GetGameInfoByRawgId(int rawgId)
        {
            if (rawgId <= 0)
            {
                return null;
            }

            if (!HasRawgCredentials)
            {
                _logger.Warn("RAWG API key not configured, cannot fetch game info for RAWG ID {0}", rawgId);
                return null;
            }

            try
            {
                var result = _rawgProxy.GetGameInfo(rawgId);

                if (result != null)
                {
                    _logger.Debug("Got game info from RAWG for RAWG ID {0}", rawgId);
                    return result;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to get game info from RAWG for RAWG ID {0}", rawgId);
            }

            return null;
        }

        /// <summary>
        /// Get game info by Steam App ID (no API key required).
        /// Queries all available sources (Steam, IGDB, RAWG) and merges results.
        /// </summary>
        public GameMetadata GetGameInfoBySteamAppId(int steamAppId)
        {
            return QueryAllSourcesBySteamAppId(steamAppId);
        }

        /// <summary>
        /// Get game by Steam App ID - primary identifier, no API key required.
        /// Merges data from all available sources.
        /// </summary>
        public GameMetadata GetGameBySteamAppId(int steamAppId)
        {
            // In mock mode, go directly to IGDB (which uses mock data files)
            if (_mockEnabled)
            {
                return _igdbProxy.GetGameBySteamAppId(steamAppId);
            }

            GameMetadata result = null;

            // Try Steam first (no API key needed!)
            try
            {
                result = _steamProxy.GetGameBySteamAppId(steamAppId);
                if (result != null)
                {
                    _logger.Debug("Got game info from Steam for App ID {0}", steamAppId);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to get game from Steam for App ID {0}", steamAppId);
            }

            // Also try IGDB to get IGDB ID and enrich metadata
            if (HasIgdbCredentials)
            {
                try
                {
                    var igdbResult = _igdbProxy.GetGameBySteamAppId(steamAppId);
                    if (igdbResult != null)
                    {
                        _logger.Debug("Got game info from IGDB for Steam App ID {0}", steamAppId);
                        result = Combine(result, igdbResult);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get game from IGDB for Steam App ID {0}", steamAppId);
                }
            }

            // Also try RAWG for additional data
            if (HasRawgCredentials)
            {
                try
                {
                    var rawgResult = _rawgProxy.GetGameBySteamAppId(steamAppId);
                    if (rawgResult != null)
                    {
                        _logger.Debug("Got game info from RAWG for Steam App ID {0}", steamAppId);
                        result = Combine(result, rawgResult);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get game from RAWG for Steam App ID {0}", steamAppId);
                }
            }

            return result;
        }

        public GameCollection GetCollectionInfo(int collectionId)
        {
            // RAWG doesn't have collection support, try IGDB
            if (HasIgdbCredentials)
            {
                try
                {
                    return _igdbProxy.GetCollectionInfo(collectionId);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get collection info from IGDB: {0}", collectionId);
                }
            }

            return null;
        }

        public List<GameMetadata> GetBulkGameInfoByIgdbIds(List<int> igdbIds)
        {
            var results = new List<GameMetadata>();

            if (igdbIds == null || !igdbIds.Any())
            {
                return results;
            }

            if (HasIgdbCredentials)
            {
                try
                {
                    var igdbResults = _igdbProxy.GetBulkGameInfo(igdbIds);
                    results.AddRange(igdbResults);

                    if (igdbResults.Count < igdbIds.Count)
                    {
                        _logger.Debug("IGDB returned {0} of {1} requested games", igdbResults.Count, igdbIds.Count);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get bulk game info from IGDB");
                }
            }

            return results;
        }

        public List<GameMetadata> GetBulkGameInfoByRawgIds(List<int> rawgIds)
        {
            var results = new List<GameMetadata>();

            if (rawgIds == null || !rawgIds.Any())
            {
                return results;
            }

            if (HasRawgCredentials)
            {
                try
                {
                    var rawgResults = _rawgProxy.GetBulkGameInfo(rawgIds);
                    results.AddRange(rawgResults);

                    if (rawgResults.Count < rawgIds.Count)
                    {
                        _logger.Debug("RAWG returned {0} of {1} requested games", rawgResults.Count, rawgIds.Count);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get bulk game info from RAWG");
                }
            }

            return results;
        }

        public List<GameMetadata> GetTrendingGames()
        {
            return CombineByTitle(
                _igdbProxy.GetTrendingGames,
                "Failed to get trending games from IGDB",
                _rawgProxy.GetTrendingGames,
                "Failed to get trending games from RAWG");
        }

        public List<GameMetadata> GetPopularGames()
        {
            return CombineByTitle(
                _igdbProxy.GetPopularGames,
                "Failed to get popular games from IGDB",
                _rawgProxy.GetPopularGames,
                "Failed to get popular games from RAWG");
        }

        public HashSet<int> GetChangedGames(DateTime startTime)
        {
            // RAWG doesn't support change detection
            // Try IGDB
            if (HasIgdbCredentials)
            {
                try
                {
                    return _igdbProxy.GetChangedGames(startTime);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get changed games from IGDB");
                }
            }

            return new HashSet<int>();
        }

        public List<Game> SearchForNewGame(string title)
        {
            // In mock mode, delegate all searches to IGDB directly
            if (_mockEnabled)
            {
                return _igdbProxy.SearchForNewGame(title);
            }

            var lowerTitle = title?.ToLowerInvariant()?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(lowerTitle))
            {
                return new List<Game>();
            }

            var cached = _searchCache.Find(lowerTitle);
            if (cached != null)
            {
                return cached;
            }

            var results = SearchForNewGameUncached(title, lowerTitle);

            // Only cache non-empty results; an empty list can mean "all providers
            // failed" and shouldn't pin "no results" for the next five minutes
            if (results.Count > 0)
            {
                _searchCache.Set(lowerTitle, results, SearchCacheLifetime);
            }

            return results;
        }

        /// <summary>
        /// One provider failing must not sink the aggregate, so callers still return an
        /// empty list - but only transport failures (the provider being unreachable, slow
        /// or erroring) are an expected Warn. Anything else is a bug in our own code
        /// (e.g. a NullReferenceException) and must not read as "no results".
        /// </summary>
        private void LogProviderFailure(Exception ex, string provider, string title)
        {
            var safeTitle = CleanseLogMessage.SanitizeLogParam(title);

            if (TransportFailure.Is(ex))
            {
                _logger.Warn(ex, "Failed to search {0} for '{1}'", provider, safeTitle);
            }
            else
            {
                _logger.Error(ex, "Unexpected error searching {0} for '{1}'", provider, safeTitle);
            }
        }

        private List<Game> SearchForNewGameUncached(string title, string lowerTitle)
        {
            // Handle direct IGDB ID lookups - these bypass normal search and credentials check
            if (IdLookupQuery.TryParse(lowerTitle, "igdb", out _))
            {
                try
                {
                    return _igdbProxy.SearchForNewGame(title);
                }
                catch (Exception ex)
                {
                    LogProviderFailure(ex, "IGDB", title);
                    return new List<Game>();
                }
            }

            // Handle direct RAWG ID lookups
            if (IdLookupQuery.TryParse(lowerTitle, "rawg", out var rawgIdTerm))
            {
                return LookupByRawgId(rawgIdTerm);
            }

            // Handle direct Steam App ID lookups (supports comma-separated IDs)
            if (IdLookupQuery.TryParse(lowerTitle, "steam", out var steamIdTerm))
            {
                return LookupBySteamAppIds(steamIdTerm);
            }

            // Fan out the three source searches in parallel. Each proxy has its
            // own independent throttle, so wall-clock cost drops from sum() to
            // max() of the three legs.
            var steamTask = SearchInBackground("Steam", _steamProxy.SearchForNewGame, title);
            var igdbTask = HasIgdbCredentials
                ? SearchInBackground("IGDB", _igdbProxy.SearchForNewGame, title)
                : Task.FromResult(new List<Game>());
            var rawgTask = HasRawgCredentials
                ? SearchInBackground("RAWG", _rawgProxy.SearchForNewGame, title)
                : Task.FromResult(new List<Game>());

            Task.WaitAll(steamTask, igdbTask, rawgTask);

            // Collapse same-title rows within each source before merging across
            // sources, keeping the most complete row of each set (see
            // CollapseSameTitleHits). Cross-source precedence below is
            // unchanged: Steam still seeds, IGDB then RAWG merge into it.
            var steamHits = SearchHitMerger.CollapseSameTitleHits(steamTask.Result, _logger);
            var igdbHits = SearchHitMerger.CollapseSameTitleHits(igdbTask.Result, _logger);
            var rawgHits = SearchHitMerger.CollapseSameTitleHits(rawgTask.Result, _logger);
            var resultsByNormalizedTitle = new Dictionary<string, Game>(StringComparer.Ordinal);

            SearchHitMerger.Add(resultsByNormalizedTitle, steamHits);
            _logger.Debug("Found {0} games from Steam for '{1}'", steamHits.Count, CleanseLogMessage.SanitizeLogParam(title));

            SearchHitMerger.Add(resultsByNormalizedTitle, igdbHits);
            _logger.Debug("Found {0} games from IGDB for '{1}'", igdbHits.Count, CleanseLogMessage.SanitizeLogParam(title));

            SearchHitMerger.Add(resultsByNormalizedTitle, rawgHits);
            _logger.Debug("Found {0} games from RAWG for '{1}'", rawgHits.Count, CleanseLogMessage.SanitizeLogParam(title));

            var allResults = resultsByNormalizedTitle.Values.ToList();

            if (!allResults.Any())
            {
                _logger.Warn("No results found for '{0}' from any metadata source", CleanseLogMessage.SanitizeLogParam(title));
            }

            return allResults;
        }

        private Task<List<Game>> SearchInBackground(string provider, Func<string, List<Game>> search, string title)
        {
            return Task.Run(() =>
            {
                try
                {
                    return search(title);
                }
                catch (Exception ex)
                {
                    LogProviderFailure(ex, provider, title);
                    return new List<Game>();
                }
            });
        }

        private List<Game> LookupByRawgId(string term)
        {
            if (int.TryParse(term, out var rawgId))
            {
                try
                {
                    var gameInfo = _rawgProxy.GetGameInfo(rawgId);
                    if (gameInfo != null)
                    {
                        _logger.Debug("Found game by RAWG ID {0}: {1}", rawgId, gameInfo.Title);
                        return new List<Game> { new Game { GameMetadata = gameInfo } };
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to lookup RAWG game for ID {0}", rawgId);
                }
            }

            return new List<Game>();
        }

        private List<Game> LookupBySteamAppIds(string term)
        {
            var results = new List<Game>();

            foreach (var idPart in term.Split(','))
            {
                if (int.TryParse(idPart.Trim(), out var steamAppId))
                {
                    try
                    {
                        var gameInfo = _steamProxy.GetGameBySteamAppId(steamAppId);
                        if (gameInfo != null)
                        {
                            _logger.Debug("Found game by Steam App ID {0}: {1}", steamAppId, gameInfo.Title);
                            var game = new Game { GameMetadata = gameInfo };

                            // Try to enrich with IGDB data
                            if (HasIgdbCredentials)
                            {
                                try
                                {
                                    var igdbGame = _igdbProxy.GetGameBySteamAppId(steamAppId);
                                    if (igdbGame != null)
                                    {
                                        GameMetadataMerger.Merge(gameInfo, igdbGame, _logger);
                                    }
                                }
                                catch (Exception ex)
                                {
                                    _logger.Debug(ex, "Failed to get IGDB data for Steam App ID {0}", steamAppId);
                                }
                            }

                            results.Add(game);
                        }
                        else
                        {
                            _logger.Debug("No game found for Steam App ID {0}", steamAppId);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Failed to lookup Steam game for App ID {0}", steamAppId);
                    }
                }
                else
                {
                    _logger.Warn("Invalid Steam App ID: '{0}'", CleanseLogMessage.SanitizeLogParam(idPart));
                }
            }

            return results;
        }

        public GameMetadata MapGameToIgdbGame(GameMetadata game)
        {
            // Try IGDB first (preferred secondary source)
            if (HasIgdbCredentials)
            {
                try
                {
                    var result = _igdbProxy.MapGameToIgdbGame(game);
                    if (result != null)
                    {
                        return result;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to map game via IGDB");
                }
            }

            // Fall back to RAWG
            if (HasRawgCredentials)
            {
                try
                {
                    var result = _rawgProxy.MapGameToIgdbGame(game);
                    if (result != null)
                    {
                        return result;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to map game via RAWG");
                }
            }

            return game;
        }

        /// <summary>
        /// Queries all available metadata sources for a Steam App ID and merges results.
        /// Steam is always queried first (no API key needed), then IGDB and RAWG if credentials exist.
        /// </summary>
        private GameMetadata QueryAllSourcesBySteamAppId(int steamAppId)
        {
            GameMetadata result = null;

            _logger.Info("QueryAllSourcesBySteamAppId: Fetching metadata for Steam App ID {0}", steamAppId);
            _logger.Info("QueryAllSourcesBySteamAppId: HasIgdbCredentials={0}, HasRawgCredentials={1}", HasIgdbCredentials, HasRawgCredentials);

            // 1. Steam (always available, no API key)
            try
            {
                result = _steamProxy.GetGameInfo(steamAppId);
                if (result != null)
                {
                    _logger.Info("QueryAllSourcesBySteamAppId: Got game from Steam: {0}", result.Title);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "QueryAllSourcesBySteamAppId: Failed to get game info from Steam for App ID {0}", steamAppId);
            }

            // 2. IGDB (if credentials available)
            if (HasIgdbCredentials)
            {
                _logger.Info("QueryAllSourcesBySteamAppId: Querying IGDB for Steam App ID {0}", steamAppId);
                try
                {
                    var igdbResult = _igdbProxy.GetGameBySteamAppId(steamAppId);
                    if (igdbResult != null)
                    {
                        _logger.Info("QueryAllSourcesBySteamAppId: Got IGDB data - Title={0}, IgdbId={1}", igdbResult.Title, igdbResult.IgdbId);
                        if (result != null)
                        {
                            GameMetadataMerger.Merge(result, igdbResult, _logger);
                            _logger.Info("QueryAllSourcesBySteamAppId: After merge - IgdbId={0}", result.IgdbId);
                        }
                        else
                        {
                            result = igdbResult;
                        }
                    }
                    else if (result != null)
                    {
                        // Steam App ID not linked in IGDB, try searching by title
                        _logger.Info("QueryAllSourcesBySteamAppId: IGDB Steam lookup failed, trying title search for '{0}'", result.Title);
                        var searchResults = _igdbProxy.SearchForNewGame(result.Title);
                        if (searchResults != null && searchResults.Any())
                        {
                            // Find the best match by title
                            var match = searchResults.FirstOrDefault(g =>
                                g.Title.Equals(result.Title, StringComparison.OrdinalIgnoreCase) ||
                                (g.GameMetadata?.Value?.CleanTitle?.Equals(result.CleanTitle, StringComparison.OrdinalIgnoreCase) == true));

                            if (match?.GameMetadata?.Value != null)
                            {
                                _logger.Info("QueryAllSourcesBySteamAppId: Found IGDB match by title: {0} (IGDB ID: {1})", match.Title, match.GameMetadata.Value.IgdbId);
                                GameMetadataMerger.Merge(result, match.GameMetadata.Value, _logger);
                            }
                            else
                            {
                                _logger.Info("QueryAllSourcesBySteamAppId: No exact IGDB title match found for '{0}'", result.Title);
                            }
                        }
                    }
                    else
                    {
                        _logger.Info("QueryAllSourcesBySteamAppId: IGDB returned null for Steam App ID {0}", steamAppId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "QueryAllSourcesBySteamAppId: Failed to get IGDB data for Steam App ID {0}", steamAppId);
                }
            }
            else
            {
                _logger.Info("QueryAllSourcesBySteamAppId: Skipping IGDB - no credentials");
            }

            // 3. RAWG (if credentials available)
            if (HasRawgCredentials)
            {
                try
                {
                    var rawgResult = _rawgProxy.GetGameBySteamAppId(steamAppId);
                    if (rawgResult != null)
                    {
                        _logger.Debug("Got RAWG data for Steam App ID {0}", steamAppId);
                        result = Combine(result, rawgResult);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to get RAWG data for Steam App ID {0}", steamAppId);
                }
            }

            return result;
        }

        private GameMetadata Combine(GameMetadata result, GameMetadata secondary)
        {
            if (result == null)
            {
                return secondary;
            }

            GameMetadataMerger.Merge(result, secondary, _logger);
            return result;
        }

        // IGDB first, then what only RAWG has
        private List<GameMetadata> CombineByTitle(Func<List<GameMetadata>> fromIgdb, string igdbFailure, Func<List<GameMetadata>> fromRawg, string rawgFailure)
        {
            var results = new List<GameMetadata>();
            var seenTitles = new HashSet<string>(StringComparer.Ordinal);

            if (HasIgdbCredentials)
            {
                AddUnseenTitles(results, seenTitles, fromIgdb, igdbFailure);
            }

            if (HasRawgCredentials)
            {
                AddUnseenTitles(results, seenTitles, fromRawg, rawgFailure);
            }

            return results.Take(20).ToList();
        }

        private void AddUnseenTitles(List<GameMetadata> results, HashSet<string> seenTitles, Func<List<GameMetadata>> fetch, string failure)
        {
            try
            {
                foreach (var game in fetch())
                {
                    if (seenTitles.Add(SearchHitMerger.NormalizeTitle(game.Title)))
                    {
                        results.Add(game);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, failure);
            }
        }
    }
}
