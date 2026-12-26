using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Collections;
using NzbDrone.Core.Games.Translations;
using NzbDrone.Core.Http;
using NzbDrone.Core.MetadataSource.IGDB.Resource;

namespace NzbDrone.Core.MetadataSource.IGDB
{
    /// <summary>
    /// IGDB API Proxy - Handles all communication with the IGDB API.
    /// See https://api-docs.igdb.com/ for API documentation.
    /// </summary>
    public class IgdbProxy : IProvideExternalGameIdMapping
    {
        private const string IgdbApiBaseUrl = "https://api.igdb.com/v4/";
        private const int MaxRetries = 3;

        protected virtual int RetryDelayBaseMs => 1000;

        private const string GameFields = @"
            fields id, name, slug, summary, storyline, category, status,
            first_release_date, aggregated_rating, aggregated_rating_count,
            rating, rating_count, total_rating, total_rating_count, hypes, follows, url,
            cover.*, screenshots.*, artworks.*, videos.*,
            genres.*, themes.*, game_modes.*, keywords.*,
            platforms.id, platforms.name, platforms.abbreviation, platforms.slug, platforms.category, platforms.generation,
            platforms.platform_family.id, platforms.platform_family.name, platforms.platform_family.slug,
            involved_companies.id, involved_companies.developer, involved_companies.publisher, involved_companies.porting, involved_companies.supporting,
            involved_companies.company.id, involved_companies.company.name, involved_companies.company.slug, involved_companies.company.description,
            game_engines.id, game_engines.name, game_engines.slug, game_engines.description,
            alternative_names.*,
            collection.id, collection.name, collection.slug,
            franchise.id, franchise.name, franchise.slug,
            franchises.id, franchises.name, franchises.slug,
            parent_game.id, parent_game.name,
            dlcs.id, dlcs.name, expansions.id, expansions.name,
            standalone_expansions.id, standalone_expansions.name,
            remakes.id, remakes.name, remasters.id, remasters.name,
            similar_games.id, similar_games.name,
            age_ratings.*, release_dates.*, release_dates.platform.*,
            websites.*, external_games.*;
        ";

        private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(10);

        // IGDB free tier allows 4 requests per second
        private static readonly TimeSpan RateLimitInterval = TimeSpan.FromMilliseconds(250);

        private static readonly HttpStatusCode[] RetryableStatusCodes =
        {
            HttpStatusCode.TooManyRequests,
            HttpStatusCode.InternalServerError,
            HttpStatusCode.BadGateway,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.GatewayTimeout
        };

        private readonly IHttpClient _httpClient;
        private readonly IIgdbAuthService _authService;
        private readonly IConfigService _configService;
        private readonly IGameService _gameService;
        private readonly IGameMetadataService _gameMetadataService;
        private readonly IGameTranslationService _gameTranslationService;
        private readonly IRateLimitService _rateLimitService;
        private readonly Logger _logger;
        private readonly IgdbMockData _mockData;

        public IgdbProxy(
            IHttpClient httpClient,
            IIgdbAuthService authService,
            IConfigService configService,
            IGameService gameService,
            IGameMetadataService gameMetadataService,
            IGameTranslationService gameTranslationService,
            IRateLimitService rateLimitService,
            Logger logger)
        {
            _httpClient = httpClient;
            _authService = authService;
            _configService = configService;
            _gameService = gameService;
            _gameMetadataService = gameMetadataService;
            _gameTranslationService = gameTranslationService;
            _rateLimitService = rateLimitService;
            _logger = logger;

            if (MockMetadata.IsEnabled())
            {
                var mockDataPath = MockMetadata.FindDataPath();
                _mockData = new IgdbMockData(mockDataPath, logger);
                _logger.Info("IgdbProxy: Mock mode enabled. Data path: {0}", mockDataPath ?? "NOT FOUND");
            }
        }

        public GameMetadata GetGameInfoByIgdbId(int igdbId)
        {
            var query = $"{GameFields} where id = {igdbId};";
            var games = ExecuteQuery<IgdbGameResource>("games", query);

            if (games == null || !games.Any())
            {
                throw new GameNotFoundException(igdbId);
            }

            return IgdbGameMapper.MapGame(games.First());
        }

        public GameMetadata GetGameBySteamAppId(int steamAppId)
        {
            // IGDB tracks Steam IDs via the external_games endpoint
            // Category 1 = Steam
            var query = $"fields game; where category = 1 & uid = \"{steamAppId}\"; limit 1;";
            var externalGames = ExecuteQuery<IgdbExternalGameResource>("external_games", query);

            if (externalGames == null || !externalGames.Any() || externalGames.First().Game == null)
            {
                _logger.Debug("No IGDB game found for Steam App ID {0}", steamAppId);
                return null;
            }

            var igdbId = externalGames.First().Game.Value;
            var result = GetGameInfoByIgdbId(igdbId);
            if (result != null)
            {
                result.SteamAppId = steamAppId;
            }

            return result;
        }

        public Dictionary<long, int> GetIgdbIdsByGogIds(ICollection<long> gogIds)
        {
            var result = new Dictionary<long, int>();

            if (gogIds == null || gogIds.Count == 0)
            {
                return result;
            }

            // IGDB tracks GOG product ids via the external_games endpoint
            // Source 5 = GOG. IGDB deprecated category in favour of external_game_source,
            // so a row may carry either one. Batched: one query resolves up to 200 ids.
            // Chunks are kept well under the 500-row response limit because a
            // single uid can match multiple external_games rows (regional and
            // re-release entries); rows past the limit would be silently lost.
            foreach (var chunk in gogIds.Distinct().Chunk(200))
            {
                var uidList = string.Join(",", chunk.Select(id => $"\"{id}\""));
                var query = $"fields game, uid; where (external_game_source = 5 | category = 5) & uid = ({uidList}); limit 500;";
                var externalGames = ExecuteQuery<IgdbExternalGameResource>("external_games", query);

                if (externalGames == null)
                {
                    continue;
                }

                foreach (var externalGame in externalGames)
                {
                    if (externalGame.Game.HasValue &&
                        long.TryParse(externalGame.Uid, out var gogId) &&
                        !result.ContainsKey(gogId))
                    {
                        result[gogId] = externalGame.Game.Value;
                    }
                }
            }

            _logger.Debug("Resolved {0} of {1} GOG product ids to IGDB ids", result.Count, gogIds.Count);

            return result;
        }

        public GameCollection GetCollectionInfo(int igdbId)
        {
            var query = $"fields id, name, slug, games.*; where id = {igdbId};";
            var collections = ExecuteQuery<IgdbCollectionResource>("collections", query);

            if (collections == null || !collections.Any())
            {
                throw new GameNotFoundException(igdbId);
            }

            return IgdbGameMapper.MapCollection(collections.First());
        }

        public List<GameMetadata> GetBulkGameInfo(List<int> igdbIds)
        {
            if (igdbIds == null || !igdbIds.Any())
            {
                return new List<GameMetadata>();
            }

            var idList = string.Join(",", igdbIds);
            var query = $"{GameFields} where id = ({idList}); limit {igdbIds.Count};";
            var games = ExecuteQuery<IgdbGameResource>("games", query);

            return games?.Select(IgdbGameMapper.MapGame).ToList() ?? new List<GameMetadata>();
        }

        public HashSet<int> GetChangedGames(DateTime startTime)
        {
            try
            {
                // IGDB uses Unix timestamps
                var unixTime = ((DateTimeOffset)startTime).ToUnixTimeSeconds();

                // Query games directly for updates - IGDB tracks updated_at on games
                var query = $"fields id; where updated_at >= {unixTime}; limit 500;";
                var games = ExecuteQuery<IgdbGameIdResource>("games", query);

                if (games == null || !games.Any())
                {
                    _logger.Debug("No changed games found since {0}", startTime);
                    return new HashSet<int>();
                }

                var changedIds = new HashSet<int>(games.Select(g => g.Id));
                _logger.Debug("Found {0} changed games since {1}", changedIds.Count, startTime);
                return changedIds;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to get changed games from IGDB, returning empty set");
                return new HashSet<int>();
            }
        }

        public List<GameMetadata> GetTrendingGames()
        {
            // Get games with high hype that are releasing soon
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var futureLimit = DateTimeOffset.UtcNow.AddMonths(6).ToUnixTimeSeconds();

            var query = $@"
                {GameFields}
                where first_release_date >= {now} & first_release_date <= {futureLimit} & hypes > 0;
                sort hypes desc;
                limit 50;
            ";

            var games = ExecuteQuery<IgdbGameResource>("games", query);
            return games?.Select(IgdbGameMapper.MapGame).ToList() ?? new List<GameMetadata>();
        }

        public List<GameMetadata> GetPopularGames()
        {
            // Get highly rated games from recent years
            var twoYearsAgo = DateTimeOffset.UtcNow.AddYears(-2).ToUnixTimeSeconds();

            var query = $@"
                {GameFields}
                where first_release_date >= {twoYearsAgo} & total_rating_count > 50;
                sort total_rating desc;
                limit 50;
            ";

            var games = ExecuteQuery<IgdbGameResource>("games", query);
            return games?.Select(IgdbGameMapper.MapGame).ToList() ?? new List<GameMetadata>();
        }

        public List<Game> SearchForNewGame(string title)
        {
            // Check for direct ID lookups
            var lowerTitle = title.ToLower().Trim();

            if (IdLookupQuery.TryParse(lowerTitle, "igdb", out var idStr))
            {
                // Support comma-separated IDs like igdb:123,456,789 — single batched query
                if (idStr.Contains(','))
                {
                    var ids = idStr.Split(',')
                        .Select(p => int.TryParse(p.Trim(), out var n) ? n : 0)
                        .Where(n => n > 0)
                        .Distinct()
                        .Take(25)
                        .ToList();

                    if (!ids.Any())
                    {
                        return new List<Game>();
                    }

                    return GetBulkGameInfo(ids)
                        .Select(meta => _gameService.FindByIgdbId(meta.IgdbId) ?? new Game { GameMetadata = meta })
                        .ToList();
                }

                if (int.TryParse(idStr, out var igdbId))
                {
                    try
                    {
                        var gameLookup = GetGameInfoByIgdbId(igdbId);
                        return gameLookup == null
                            ? new List<Game>()
                            : new List<Game> { _gameService.FindByIgdbId(gameLookup.IgdbId) ?? new Game { GameMetadata = gameLookup } };
                    }
                    catch (GameNotFoundException)
                    {
                        return new List<Game>();
                    }
                }
            }

            if (IdLookupQuery.TryParse(lowerTitle, "steam", out var steamIdStr))
            {
                if (int.TryParse(steamIdStr, out var steamAppId))
                {
                    var gameLookup = GetGameBySteamAppId(steamAppId);
                    if (gameLookup != null)
                    {
                        return new List<Game> { _gameService.FindByIgdbId(gameLookup.IgdbId) ?? new Game { GameMetadata = gameLookup } };
                    }

                    return new List<Game>();
                }
            }

            // Parse the title for year information
            var parserResult = Parser.Parser.ParseGameTitle(title, true);
            var searchTitle = parserResult?.PrimaryGameTitle ?? title;

            // Use IGDB search endpoint
            // Include null category for games without category set (e.g., Metroid Prime 4)
            var query = $@"
                {GameFields}
                search ""{EscapeQuery(searchTitle)}"";
                where category = null | category = (0, 2, 4, 8, 9, 10, 11);
                limit 20;
            ";

            var games = ExecuteQuery<IgdbGameResource>("games", query);

            if (games == null || !games.Any())
            {
                return new List<Game>();
            }

            return games.Select(g =>
            {
                var existingGame = _gameService.FindByIgdbId(g.Id);
                if (existingGame != null)
                {
                    existingGame.GameMetadata.Value.Translations = _gameTranslationService.GetAllTranslationsForGameMetadata(existingGame.GameMetadataId);
                    return existingGame;
                }

                return new Game { GameMetadata = IgdbGameMapper.MapGame(g) };
            }).ToList();
        }

        public GameMetadata MapGameToIgdbGame(GameMetadata game)
        {
            try
            {
                if (game.IgdbId > 0)
                {
                    var existing = _gameMetadataService.FindByIgdbId(game.IgdbId);
                    if (existing != null)
                    {
                        return existing;
                    }

                    return GetGameInfoByIgdbId(game.IgdbId);
                }

                // Search by title
                var yearStr = game.Year > 1900 ? $" {game.Year}" : "";
                var searchResult = SearchForNewGame(game.Title + yearStr).FirstOrDefault();

                return searchResult?.GameMetadata?.Value;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Couldn't map game {0} to IGDB. It will not be added.", game.Title);
                return null;
            }
        }

        private List<T> ExecuteQuery<T>(string endpoint, string query)
            where T : class
        {
            if (_mockData != null)
            {
                return _mockData.Load<T>(query);
            }

            var accessToken = _authService.GetAccessToken();

            if (string.IsNullOrEmpty(accessToken))
            {
                _logger.Error("No IGDB access token available. Please configure IGDB credentials.");
                return new List<T>();
            }

            var tokenRenewed = false;

            for (var attempt = 0; attempt <= MaxRetries; attempt++)
            {
                // Enforce rate limit before making request
                EnforceRateLimit();

                var requestBuilder = new HttpRequestBuilder($"{IgdbApiBaseUrl}{endpoint}")
                    .Post()
                    .SetHeader("Client-ID", _authService.ClientId)
                    .SetHeader("Authorization", $"Bearer {accessToken}");

                var request = requestBuilder.Build();
                request.Headers.ContentType = "text/plain";
                request.SetContent(query);
                request.AllowAutoRedirect = true;
                request.SuppressHttpError = true;

                HttpResponse<List<T>> response;

                try
                {
                    response = _httpClient.Post<List<T>>(request);
                }
                catch (Exception ex) when (attempt < MaxRetries && IsTransientException(ex))
                {
                    var delay = GetRetryDelay(attempt, null);
                    _logger.Warn("IGDB request failed (attempt {0}/{1}), retrying in {2}ms: {3}", attempt + 1, MaxRetries + 1, (int)delay.TotalMilliseconds, ex.Message);
                    WaitBeforeRetry(delay);
                    continue;
                }

                if (response.HasHttpError)
                {
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        return new List<T>();
                    }

                    if (response.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        // Twitch can revoke a token before its stated expiry, so a rejected token
                        // is replaced once before the credentials themselves are blamed.
                        if (!tokenRenewed)
                        {
                            tokenRenewed = true;
                            _authService.InvalidateAccessToken(accessToken);

                            var renewedToken = _authService.GetAccessToken();

                            if (renewedToken.IsNotNullOrWhiteSpace() && renewedToken != accessToken)
                            {
                                _logger.Debug("IGDB rejected the cached access token, retrying with a new one");
                                accessToken = renewedToken;

                                // Not a transient failure, so it doesn't use up one of those retries
                                attempt--;
                                continue;
                            }
                        }

                        _logger.Error("IGDB authentication failed. Please check your credentials.");
                        throw new HttpException(request, response);
                    }

                    if (attempt < MaxRetries && RetryableStatusCodes.Contains(response.StatusCode))
                    {
                        var delay = GetRetryDelay(attempt, response);

                        // A server-requested wait longer than we are willing to hold a request
                        // thread for is not retried at all: surface it, like the other proxies do.
                        if (delay <= MaxRetryDelay)
                        {
                            _logger.Warn("IGDB API returned {0} (attempt {1}/{2}), retrying in {3}ms", response.StatusCode, attempt + 1, MaxRetries + 1, (int)delay.TotalMilliseconds);
                            WaitBeforeRetry(delay);
                            continue;
                        }

                        _logger.Warn("IGDB API returned {0} asking for a {1}s wait, longer than the {2}s limit; not retrying", response.StatusCode, (int)delay.TotalSeconds, (int)MaxRetryDelay.TotalSeconds);
                    }

                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        throw new TooManyRequestsException(request, response);
                    }

                    _logger.Error("IGDB API error: {0} - {1}", response.StatusCode, response.Content);
                    throw new HttpException(request, response);
                }

                return response.Resource ?? new List<T>();
            }

            return new List<T>();
        }

        private static bool IsTransientException(Exception ex)
        {
            return ex is System.Net.Http.HttpRequestException ||
                   ex is System.Threading.Tasks.TaskCanceledException ||
                   ex is TimeoutException;
        }

        // Honours Retry-After when IGDB sends one, otherwise backs off exponentially.
        private TimeSpan GetRetryDelay(int attempt, HttpResponse response)
        {
            var retryAfter = response?.Headers["Retry-After"];

            if (retryAfter.IsNotNullOrWhiteSpace())
            {
                if (int.TryParse(retryAfter, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
                {
                    return TimeSpan.FromSeconds(seconds);
                }

                if (DateTimeOffset.TryParse(retryAfter, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    var wait = date - DateTimeOffset.UtcNow;
                    return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
                }
            }

            return TimeSpan.FromMilliseconds(Math.Pow(2, attempt) * RetryDelayBaseMs);
        }

        // Waits through the shared igdb_api rate-limit slot rather than sleeping privately, so
        // concurrent searches queue behind one backoff instead of each sleeping and then
        // retrying together. The caller bounds the delay by MaxRetryDelay.
        private void WaitBeforeRetry(TimeSpan delay)
        {
            _rateLimitService.WaitAndPulse("igdb_api", delay > RateLimitInterval ? delay : RateLimitInterval);
        }

        private void EnforceRateLimit()
        {
            _rateLimitService.WaitAndPulse("igdb_api", RateLimitInterval);
        }

        private string EscapeQuery(string input)
        {
            return input
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\n", " ")
                .Replace("\r", " ");
        }
    }
}
