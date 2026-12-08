using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Collections;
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
            _mockEnabled = IsMockMode();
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
                        if (result != null)
                        {
                            // Merge IGDB data into Steam result
                            MergeMetadata(result, igdbResult);
                        }
                        else
                        {
                            result = igdbResult;
                        }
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
                        if (result != null)
                        {
                            MergeMetadata(result, rawgResult);
                        }
                        else
                        {
                            result = rawgResult;
                        }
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

        public List<GameMetadata> GetBulkGameInfoBySteamAppIds(List<int> steamAppIds)
        {
            var results = new List<GameMetadata>();

            if (steamAppIds == null || !steamAppIds.Any())
            {
                return results;
            }

            foreach (var steamAppId in steamAppIds.Take(20))
            {
                try
                {
                    var result = GetGameBySteamAppId(steamAppId);
                    if (result != null)
                    {
                        results.Add(result);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to get game info for Steam App ID {0}", steamAppId);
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
            var allResults = new List<GameMetadata>();
            var seenNormalizedTitles = new HashSet<string>(StringComparer.Ordinal);

            // Try IGDB first (preferred secondary source)
            if (HasIgdbCredentials)
            {
                try
                {
                    var igdbResults = _igdbProxy.GetTrendingGames();
                    foreach (var game in igdbResults)
                    {
                        var normalizedTitle = NormalizeTitleForComparison(game.Title);
                        if (seenNormalizedTitles.Add(normalizedTitle))
                        {
                            allResults.Add(game);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get trending games from IGDB");
                }
            }

            // Add RAWG results that aren't already in the list
            if (HasRawgCredentials)
            {
                try
                {
                    var rawgResults = _rawgProxy.GetTrendingGames();
                    foreach (var game in rawgResults)
                    {
                        var normalizedTitle = NormalizeTitleForComparison(game.Title);
                        if (seenNormalizedTitles.Add(normalizedTitle))
                        {
                            allResults.Add(game);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get trending games from RAWG");
                }
            }

            return allResults.Take(20).ToList();
        }

        public List<GameMetadata> GetPopularGames()
        {
            var allResults = new List<GameMetadata>();
            var seenNormalizedTitles = new HashSet<string>(StringComparer.Ordinal);

            // Try IGDB first (preferred secondary source)
            if (HasIgdbCredentials)
            {
                try
                {
                    var igdbResults = _igdbProxy.GetPopularGames();
                    foreach (var game in igdbResults)
                    {
                        var normalizedTitle = NormalizeTitleForComparison(game.Title);
                        if (seenNormalizedTitles.Add(normalizedTitle))
                        {
                            allResults.Add(game);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get popular games from IGDB");
                }
            }

            // Add RAWG results that aren't already in the list
            if (HasRawgCredentials)
            {
                try
                {
                    var rawgResults = _rawgProxy.GetPopularGames();
                    foreach (var game in rawgResults)
                    {
                        var normalizedTitle = NormalizeTitleForComparison(game.Title);
                        if (seenNormalizedTitles.Add(normalizedTitle))
                        {
                            allResults.Add(game);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get popular games from RAWG");
                }
            }

            return allResults.Take(20).ToList();
        }

        public HashSet<int> GetChangedGames(DateTime startTime)
        {
            var changedIds = new HashSet<int>();

            // RAWG doesn't support change detection
            // Try IGDB
            if (HasIgdbCredentials)
            {
                try
                {
                    var igdbChanges = _igdbProxy.GetChangedGames(startTime);
                    foreach (var id in igdbChanges)
                    {
                        changedIds.Add(id);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get changed games from IGDB");
                }
            }

            return changedIds;
        }

        /// <summary>
        /// Get similar games by merging recommendations from RAWG (first) and IGDB.
        /// Returns a list of IGDB IDs for similar games.
        /// RAWG suggestions are converted to IGDB IDs where possible.
        /// </summary>
        public List<int> GetSimilarGames(string title, int igdbId)
        {
            var recommendations = new List<int>();
            var seenIds = new HashSet<int>();

            // Try RAWG first (better recommendations for newer games)
            if (HasRawgCredentials && HasIgdbCredentials)
            {
                try
                {
                    // Find the game's RAWG slug by title
                    var rawgSlug = _rawgProxy.FindGameSlug(title);
                    if (!string.IsNullOrEmpty(rawgSlug))
                    {
                        var rawgSuggestions = _rawgProxy.GetSuggestedGames(rawgSlug, 10);
                        _logger.Debug("Got {0} suggestions from RAWG for '{1}'", rawgSuggestions.Count, title);

                        // Convert RAWG IDs to IGDB IDs by looking up each game
                        foreach (var rawgId in rawgSuggestions)
                        {
                            try
                            {
                                var rawgGame = _rawgProxy.GetGameInfo(rawgId);
                                if (rawgGame != null && !string.IsNullOrEmpty(rawgGame.Title))
                                {
                                    // Search IGDB for this game by title
                                    var igdbResults = _igdbProxy.SearchForNewGame(rawgGame.Title);
                                    var match = igdbResults?.FirstOrDefault(g =>
                                        g.Title.Equals(rawgGame.Title, StringComparison.OrdinalIgnoreCase) ||
                                        (g.GameMetadata?.Value?.Year == rawgGame.Year && g.GameMetadata?.Value?.CleanTitle?.Equals(rawgGame.CleanTitle, StringComparison.OrdinalIgnoreCase) == true));

                                    if (match?.GameMetadata?.Value?.IgdbId > 0)
                                    {
                                        var matchedIgdbId = match.GameMetadata.Value.IgdbId;
                                        if (seenIds.Add(matchedIgdbId))
                                        {
                                            recommendations.Add(matchedIgdbId);
                                            _logger.Debug("Converted RAWG suggestion '{0}' to IGDB ID {1}", rawgGame.Title, matchedIgdbId);
                                        }
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                _logger.Trace(ex, "Failed to convert RAWG ID {0} to IGDB ID", rawgId);
                            }

                            // Limit API calls
                            if (recommendations.Count >= 6)
                            {
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to get RAWG suggestions for '{0}'", title);
                }
            }

            // Then add IGDB recommendations
            if (igdbId > 0 && HasIgdbCredentials)
            {
                try
                {
                    var igdbGame = _igdbProxy.GetGameInfoByIgdbId(igdbId);
                    if (igdbGame?.IgdbRecommendations != null)
                    {
                        foreach (var id in igdbGame.IgdbRecommendations)
                        {
                            if (seenIds.Add(id))
                            {
                                recommendations.Add(id);
                            }
                        }

                        _logger.Debug("Added {0} recommendations from IGDB for IGDB ID {1}", igdbGame.IgdbRecommendations.Count, igdbId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to get IGDB recommendations for IGDB ID {0}", igdbId);
                }
            }

            return recommendations;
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

            if (ex is HttpException or HttpRequestException or WebException or TaskCanceledException)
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
            var allResults = new List<Game>();
            var resultsByNormalizedTitle = new Dictionary<string, Game>(StringComparer.Ordinal);

            // Handle direct IGDB ID lookups - these bypass normal search and credentials check
            if (lowerTitle.StartsWith("igdb:") || lowerTitle.StartsWith("igdbid:"))
            {
                try
                {
                    var igdbResults = _igdbProxy.SearchForNewGame(title);
                    return igdbResults;
                }
                catch (Exception ex)
                {
                    LogProviderFailure(ex, "IGDB", title);
                    return new List<Game>();
                }
            }

            // Handle direct RAWG ID lookups
            if (lowerTitle.StartsWith("rawg:") || lowerTitle.StartsWith("rawgid:"))
            {
                var idStr = lowerTitle.Split(':')[1].Trim();
                if (int.TryParse(idStr, out var rawgId))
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

            // Handle direct Steam App ID lookups (supports comma-separated IDs)
            if (lowerTitle.StartsWith("steam:") || lowerTitle.StartsWith("steamid:"))
            {
                var idStr = lowerTitle.Split(':')[1].Trim();
                var idParts = idStr.Split(',');
                var results = new List<Game>();

                foreach (var idPart in idParts)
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
                                            MergeMetadata(gameInfo, igdbGame);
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

            // Fan out the three source searches in parallel. Each proxy has its
            // own independent throttle, so wall-clock cost drops from sum() to
            // max() of the three legs.
            var steamTask = Task.Run(() =>
            {
                try
                {
                    return _steamProxy.SearchForNewGame(title);
                }
                catch (Exception ex)
                {
                    LogProviderFailure(ex, "Steam", title);
                    return new List<Game>();
                }
            });

            var igdbTask = HasIgdbCredentials
                ? Task.Run(() =>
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
                })
                : Task.FromResult(new List<Game>());

            var rawgTask = HasRawgCredentials
                ? Task.Run(() =>
                {
                    try
                    {
                        return _rawgProxy.SearchForNewGame(title);
                    }
                    catch (Exception ex)
                    {
                        LogProviderFailure(ex, "RAWG", title);
                        return new List<Game>();
                    }
                })
                : Task.FromResult(new List<Game>());

            Task.WaitAll(steamTask, igdbTask, rawgTask);

            // Collapse same-title rows within each source before merging across
            // sources, keeping the most complete row of each set (see
            // CollapseSameTitleHits). Cross-source precedence below is
            // unchanged: Steam still seeds, IGDB then RAWG merge into it.
            var steamHits = CollapseSameTitleHits(steamTask.Result);
            var igdbHits = CollapseSameTitleHits(igdbTask.Result);
            var rawgHits = CollapseSameTitleHits(rawgTask.Result);

            // Steam seeds the dictionary first; IGDB then RAWG merge into existing
            // entries to preserve the pre-parallel merge precedence.
            foreach (var game in steamHits)
            {
                var normalizedTitle = NormalizeTitleForComparison(game.Title);
                resultsByNormalizedTitle[normalizedTitle] = game;
            }

            _logger.Debug("Found {0} games from Steam for '{1}'", steamHits.Count, CleanseLogMessage.SanitizeLogParam(title));

            foreach (var game in igdbHits)
            {
                var normalizedTitle = NormalizeTitleForComparison(game.Title);
                if (resultsByNormalizedTitle.TryGetValue(normalizedTitle, out var existing))
                {
                    MergeGameMetadata(existing, game);
                }
                else
                {
                    resultsByNormalizedTitle[normalizedTitle] = game;
                }
            }

            _logger.Debug("Found {0} games from IGDB for '{1}'", igdbHits.Count, CleanseLogMessage.SanitizeLogParam(title));

            foreach (var game in rawgHits)
            {
                var normalizedTitle = NormalizeTitleForComparison(game.Title);
                if (resultsByNormalizedTitle.TryGetValue(normalizedTitle, out var existing))
                {
                    MergeGameMetadata(existing, game);
                }
                else
                {
                    resultsByNormalizedTitle[normalizedTitle] = game;
                }
            }

            _logger.Debug("Found {0} games from RAWG for '{1}'", rawgHits.Count, CleanseLogMessage.SanitizeLogParam(title));

            allResults = resultsByNormalizedTitle.Values.ToList();

            if (!allResults.Any())
            {
                _logger.Warn("No results found for '{0}' from any metadata source", CleanseLogMessage.SanitizeLogParam(title));
            }

            return allResults;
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
                            MergeMetadata(result, igdbResult);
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
                                MergeMetadata(result, match.GameMetadata.Value);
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
                        if (result != null)
                        {
                            MergeMetadata(result, rawgResult);
                        }
                        else
                        {
                            result = rawgResult;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to get RAWG data for Steam App ID {0}", steamAppId);
                }
            }

            return result;
        }

        /// <summary>
        /// Merges metadata from a secondary source into an existing GameMetadata.
        /// </summary>
        private void MergeMetadata(GameMetadata existing, GameMetadata secondary)
        {
            if (existing == null || secondary == null)
            {
                return;
            }

            _logger.Info("MergeMetadata: Merging {0} with secondary ParentGameId={1}", existing.Title, secondary.ParentGameId);

            // Add IGDB ID if missing
            if (existing.IgdbId == 0 && secondary.IgdbId > 0)
            {
                existing.IgdbId = secondary.IgdbId;
            }

            // Add IGDB slug if missing
            if (string.IsNullOrEmpty(existing.IgdbSlug) && !string.IsNullOrEmpty(secondary.IgdbSlug))
            {
                existing.IgdbSlug = secondary.IgdbSlug;
            }

            // Add parent game ID if missing (for DLC linking)
            if ((existing.ParentGameId == null || existing.ParentGameId == 0) && secondary.ParentGameId > 0)
            {
                _logger.Info("MergeMetadata: Setting ParentGameId to {0}", secondary.ParentGameId);
                existing.ParentGameId = secondary.ParentGameId;
            }

            // Add IGDB DLC IDs if missing
            if ((existing.IgdbDlcIds == null || !existing.IgdbDlcIds.Any()) && secondary.IgdbDlcIds != null && secondary.IgdbDlcIds.Any())
            {
                existing.IgdbDlcIds = secondary.IgdbDlcIds;
            }

            // Add Steam DLC IDs if missing
            if ((existing.SteamDlcIds == null || !existing.SteamDlcIds.Any()) && secondary.SteamDlcIds != null && secondary.SteamDlcIds.Any())
            {
                existing.SteamDlcIds = secondary.SteamDlcIds;
            }

            // Add DLC references if missing
            if ((existing.DlcReferences == null || !existing.DlcReferences.Any()) && secondary.DlcReferences != null && secondary.DlcReferences.Any())
            {
                existing.DlcReferences = secondary.DlcReferences;
            }

            // Merge images - add IGDB images at the front
            if (secondary.Images != null && secondary.Images.Any())
            {
                existing.Images ??= new List<MediaCover.MediaCover>();
                var insertIndex = 0;
                foreach (var image in secondary.Images)
                {
                    if (image.RemoteUrl?.Contains("igdb.com") == true)
                    {
                        existing.Images.Insert(insertIndex++, image);
                    }
                    else if (!existing.Images.Any(i => i.CoverType == image.CoverType))
                    {
                        existing.Images.Add(image);
                    }
                }
            }

            // Add IGDB rating if missing
            if (secondary.Ratings?.Igdb != null && existing.Ratings?.Igdb == null)
            {
                existing.Ratings ??= new Ratings();
                existing.Ratings.Igdb = secondary.Ratings.Igdb;
            }

            // Add overview if missing
            if (string.IsNullOrEmpty(existing.Overview) && !string.IsNullOrEmpty(secondary.Overview))
            {
                existing.Overview = secondary.Overview;
            }

            // Add genres if missing
            if ((existing.Genres == null || !existing.Genres.Any()) && secondary.Genres != null && secondary.Genres.Any())
            {
                existing.Genres = secondary.Genres;
            }

            // Add developer/studio/publisher if missing (Studio drives the
            // UI's Developer column and sort)
            if (string.IsNullOrEmpty(existing.Developer) && !string.IsNullOrEmpty(secondary.Developer))
            {
                existing.Developer = secondary.Developer;
            }

            if (string.IsNullOrEmpty(existing.Studio) && !string.IsNullOrEmpty(secondary.Studio))
            {
                existing.Studio = secondary.Studio;
            }

            if (string.IsNullOrEmpty(existing.Publisher) && !string.IsNullOrEmpty(secondary.Publisher))
            {
                existing.Publisher = secondary.Publisher;
            }

            // Add RAWG recommendations if missing (keep separate from IGDB recommendations)
            if ((existing.RawgRecommendations == null || !existing.RawgRecommendations.Any()) &&
                secondary.RawgRecommendations != null && secondary.RawgRecommendations.Any())
            {
                existing.RawgRecommendations = secondary.RawgRecommendations;
            }

            // Add IGDB recommendations if missing (keep separate from RAWG recommendations)
            if ((existing.IgdbRecommendations == null || !existing.IgdbRecommendations.Any()) &&
                secondary.IgdbRecommendations != null && secondary.IgdbRecommendations.Any())
            {
                existing.IgdbRecommendations = secondary.IgdbRecommendations;
            }
        }

        /// <summary>
        /// Merges metadata from a secondary source into an existing game result.
        /// Takes the best data from each source (e.g., IGDB images, IDs, ratings).
        /// </summary>
        private void MergeGameMetadata(Game existing, Game secondary)
        {
            var existingMeta = existing.GameMetadata?.Value;
            var secondaryMeta = secondary.GameMetadata?.Value;

            if (existingMeta == null || secondaryMeta == null)
            {
                return;
            }

            // Add IGDB ID if missing
            if (existingMeta.IgdbId == 0 && secondaryMeta.IgdbId > 0)
            {
                existingMeta.IgdbId = secondaryMeta.IgdbId;
            }

            // Add IGDB slug if missing
            if (string.IsNullOrEmpty(existingMeta.IgdbSlug) && !string.IsNullOrEmpty(secondaryMeta.IgdbSlug))
            {
                existingMeta.IgdbSlug = secondaryMeta.IgdbSlug;
            }

            // Merge images - add IGDB images at the front (they're more reliable than Steam CDN)
            if (secondaryMeta.Images != null && secondaryMeta.Images.Any())
            {
                existingMeta.Images ??= new List<MediaCover.MediaCover>();

                // Insert IGDB images at the beginning so they're tried first
                var insertIndex = 0;
                foreach (var image in secondaryMeta.Images)
                {
                    // Only add if it's from IGDB (has igdb.com in URL)
                    if (image.RemoteUrl?.Contains("igdb.com") == true)
                    {
                        existingMeta.Images.Insert(insertIndex++, image);
                    }
                    else if (!existingMeta.Images.Any(i => i.CoverType == image.CoverType))
                    {
                        // For non-IGDB images, only add if we don't have this type
                        existingMeta.Images.Add(image);
                    }
                }
            }

            // Add IGDB rating if missing
            if (secondaryMeta.Ratings?.Igdb != null && existingMeta.Ratings?.Igdb == null)
            {
                existingMeta.Ratings ??= new Ratings();
                existingMeta.Ratings.Igdb = secondaryMeta.Ratings.Igdb;
            }

            // Add overview if missing
            if (string.IsNullOrEmpty(existingMeta.Overview) && !string.IsNullOrEmpty(secondaryMeta.Overview))
            {
                existingMeta.Overview = secondaryMeta.Overview;
            }

            // Add genres if missing
            if ((existingMeta.Genres == null || !existingMeta.Genres.Any()) &&
                secondaryMeta.Genres != null && secondaryMeta.Genres.Any())
            {
                existingMeta.Genres = secondaryMeta.Genres;
            }
        }

        /// <summary>
        /// Collapses rows that share a normalized title down to one, keeping the
        /// most complete row rather than whichever the source happened to return
        /// first.
        ///
        /// IGDB carries several rows for a popular title: the released original
        /// plus unreleased fan ports and stubs. Searching "Metroid Dread"
        /// returns id 323061 (PC, no release date, a stub) BEFORE id 15698 (the
        /// real Nintendo Switch game). The dictionary below is keyed on the
        /// normalized title, so the stub won the key and the Switch row was
        /// merged into it — and MergeGameMetadata never overwrites a populated
        /// field, so the surviving row kept the stub's IgdbId and its PC-only
        /// platform list. Adding that row then legitimately derived platform
        /// 'pc' for what the user searched for as a Switch exclusive.
        /// </summary>
        private List<Game> CollapseSameTitleHits(List<Game> hits)
        {
            if (hits == null || hits.Count < 2)
            {
                return hits ?? new List<Game>();
            }

            var collapsed = new List<Game>();

            foreach (var group in hits.GroupBy(g => NormalizeTitleForComparison(g.Title)))
            {
                // OrderByDescending is stable, so an all-equal group keeps the
                // source's own ordering.
                var ordered = group.OrderByDescending(CompletenessScore).ToList();
                var best = ordered[0];

                foreach (var other in ordered.Skip(1))
                {
                    MergeGameMetadata(best, other);
                }

                if (ordered.Count > 1)
                {
                    _logger.Debug("Collapsed {0} same-title rows for '{1}' onto IgdbId {2}",
                        ordered.Count,
                        CleanseLogMessage.SanitizeLogParam(best.Title),
                        best.GameMetadata?.Value?.IgdbId ?? 0);
                }

                collapsed.Add(best);
            }

            return collapsed;
        }

        /// <summary>
        /// How much a search hit actually tells us, used only to pick between
        /// rows that share a title. A released row beats an unreleased stub;
        /// a library entry always wins so an existing entry never disappears
        /// from search results.
        /// </summary>
        private static int CompletenessScore(Game game)
        {
            var meta = game?.GameMetadata?.Value;

            if (meta == null)
            {
                return -1;
            }

            var score = 0;

            if (game.Id > 0)
            {
                score += 100;
            }

            if (meta.PhysicalRelease.HasValue || meta.DigitalRelease.HasValue || meta.Year > 0)
            {
                score += 8;
            }

            if (meta.Platforms != null)
            {
                score += Math.Min(meta.Platforms.Count, 4);
            }

            if (!string.IsNullOrWhiteSpace(meta.Overview))
            {
                score += 2;
            }

            if (meta.Images != null && meta.Images.Any())
            {
                score += 1;
            }

            return score;
        }

        private static bool IsMockMode()
        {
            var envValue = Environment.GetEnvironmentVariable("GAMARR_MOCK_METADATA")
                        ?? Environment.GetEnvironmentVariable("gamarr_mock_metadata");

            return !string.IsNullOrEmpty(envValue) &&
                   (envValue.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                    envValue.Equals("1", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Normalizes a title for comparison by removing punctuation, extra whitespace,
        /// and converting to lowercase. This helps identify duplicate games across providers
        /// that may format titles differently (e.g., "ELDEN RING NIGHTREIGN" vs "Elden Ring: Nightreign").
        /// </summary>
        private static string NormalizeTitleForComparison(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return string.Empty;
            }

            // Remove punctuation and special characters, keep only letters, numbers, and spaces
            var normalized = Regex.Replace(title, @"[^\p{L}\p{N}\s]", " ");

            // Normalize whitespace (multiple spaces to single space)
            normalized = Regex.Replace(normalized, @"\s+", " ");

            // Trim and lowercase
            return normalized.Trim().ToLowerInvariant();
        }
    }
}
