using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MetadataSource.RAWG.Resource;

namespace NzbDrone.Core.MetadataSource.RAWG
{
    public class RawgProxy
    {
        private const string RawgApiBaseUrl = "https://api.rawg.io/api/";

        // Conservative rate limit to be a good API citizen (2 requests per second)
        private static readonly TimeSpan RateLimitInterval = TimeSpan.FromMilliseconds(500);

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;
        private readonly IGameService _gameService;
        private readonly IGameMetadataService _gameMetadataService;
        private readonly IRateLimitService _rateLimitService;
        private readonly Logger _logger;

        public RawgProxy(
            IHttpClient httpClient,
            IConfigService configService,
            IGameService gameService,
            IGameMetadataService gameMetadataService,
            IRateLimitService rateLimitService,
            Logger logger)
        {
            _httpClient = httpClient;
            _configService = configService;
            _gameService = gameService;
            _gameMetadataService = gameMetadataService;
            _rateLimitService = rateLimitService;
            _logger = logger;
        }

        public GameMetadata GetGameInfo(int rawgId)
        {
            var apiKey = _configService.RawgApiKey;

            if (string.IsNullOrEmpty(apiKey))
            {
                _logger.Warn("RAWG API key not configured. Please set it in Settings -> General.");
                throw new InvalidOperationException("RAWG API key not configured");
            }

            var response = Get<RawgGameResource>(Request($"games/{rawgId}", apiKey));

            if (response.Resource == null)
            {
                throw new GameNotFoundException(rawgId);
            }

            var game = RawgGameMapper.Map(response.Resource);

            // Fetch suggested games and store as RawgRecommendations
            var slug = response.Resource.Slug ?? rawgId.ToString();
            game.RawgRecommendations = GetSuggestedGames(slug, 10);

            return game;
        }

        public GameMetadata GetGameBySteamAppId(int steamAppId)
        {
            // RAWG can search by stores parameter with Steam ID
            var apiKey = _configService.RawgApiKey;

            if (string.IsNullOrEmpty(apiKey))
            {
                _logger.Warn("RAWG API key not configured.");
                return null;
            }

            // Search RAWG by Steam store ID
            var request = Request("games", apiKey)
                .AddQueryParam("stores", "1") // Steam store ID in RAWG
                .AddQueryParam("search", steamAppId.ToString())
                .AddQueryParam("page_size", 5);

            try
            {
                var response = Get<RawgSearchResult>(request);
                var game = response.Resource?.Results?.FirstOrDefault();

                if (game == null)
                {
                    _logger.Debug("No RAWG game found for Steam App ID {0}", steamAppId);
                    return null;
                }

                var metadata = RawgGameMapper.Map(game);
                metadata.SteamAppId = steamAppId;

                // Fetch suggested games for recommendations
                if (game.Slug != null)
                {
                    metadata.RawgRecommendations = GetSuggestedGames(game.Slug, 10);
                }

                return metadata;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed to lookup Steam App ID {0} in RAWG", steamAppId);
                return null;
            }
        }

        public List<GameMetadata> GetBulkGameInfo(List<int> rawgIds)
        {
            if (rawgIds == null || !rawgIds.Any())
            {
                return new List<GameMetadata>();
            }

            var apiKey = _configService.RawgApiKey;
            if (string.IsNullOrEmpty(apiKey))
            {
                return new List<GameMetadata>();
            }

            // RAWG has no batch endpoint, but bulk callers don't need per-game
            // recommendations — skip the second per-id call GetGameInfo makes.
            var games = new List<GameMetadata>();
            foreach (var id in rawgIds.Take(20))
            {
                try
                {
                    var response = Get<RawgGameResource>(Request($"games/{id}", apiKey));

                    if (response.Resource != null)
                    {
                        games.Add(RawgGameMapper.Map(response.Resource));
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get game info for RAWG ID {0}", id);
                }
            }

            return games;
        }

        public List<GameMetadata> GetTrendingGames()
        {
            // Get recently released games sorted by popularity/additions
            // RAWG "dates" param filters by release date range
            var threeMonthsAgo = DateTime.UtcNow.AddMonths(-3).ToString("yyyy-MM-dd");
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

            return SearchGamesWithDates($"{threeMonthsAgo},{today}", ordering: "-added", pageSize: 20);
        }

        public List<GameMetadata> GetPopularGames()
        {
            // Get highly rated games from the last 2 years
            var twoYearsAgo = DateTime.UtcNow.AddYears(-2).ToString("yyyy-MM-dd");
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

            return SearchGamesWithDates($"{twoYearsAgo},{today}", ordering: "-rating", pageSize: 20);
        }

        public List<Game> SearchForNewGame(string title)
        {
            var results = SearchGames(title, pageSize: 15);

            return results.Select(metadata =>
            {
                // Check by RawgId first (since RAWG results have RawgId set)
                var existingGame = _gameService.FindByRawgId(metadata.RawgId);
                return existingGame ?? new Game { GameMetadata = metadata };
            }).ToList();
        }

        public GameMetadata MapGameToIgdbGame(GameMetadata game)
        {
            if (game.IgdbId > 0)
            {
                var existingGame = _gameMetadataService.FindByIgdbId(game.IgdbId);
                if (existingGame != null)
                {
                    return existingGame;
                }

                try
                {
                    return GetGameInfo(game.IgdbId);
                }
                catch
                {
                    return game;
                }
            }

            return game;
        }

        private List<GameMetadata> SearchGames(string query, string ordering = null, int pageSize = 10)
        {
            return SearchGamesWithDates(null, query, ordering, pageSize);
        }

        private List<GameMetadata> SearchGamesWithDates(string dates, string query = null, string ordering = null, int pageSize = 10)
        {
            var apiKey = _configService.RawgApiKey;

            if (string.IsNullOrEmpty(apiKey))
            {
                _logger.Warn("RAWG API key not configured. Please set it in Settings -> General.");
                return new List<GameMetadata>();
            }

            var requestBuilder = Request("games", apiKey)
                .AddQueryParam("page_size", pageSize);

            if (!string.IsNullOrWhiteSpace(query))
            {
                requestBuilder.AddQueryParam("search", query);
                requestBuilder.AddQueryParam("search_precise", "true");
            }

            if (!string.IsNullOrWhiteSpace(dates))
            {
                requestBuilder.AddQueryParam("dates", dates);
            }

            if (!string.IsNullOrWhiteSpace(ordering))
            {
                requestBuilder.AddQueryParam("ordering", ordering);
            }

            try
            {
                var response = Get<RawgSearchResult>(requestBuilder);

                if (response.Resource?.Results == null)
                {
                    return new List<GameMetadata>();
                }

                return response.Resource.Results
                    .Select(RawgGameMapper.MapBasic)
                    .Where(g => g != null)
                    .ToList();
            }
            catch (HttpException ex)
            {
                _logger.Error(ex, "Failed to search RAWG for '{0}'", CleanseLogMessage.SanitizeLogParam(query));
                return new List<GameMetadata>();
            }
        }

        /// <summary>
        /// Get suggested/similar games for a game by its RAWG slug or ID.
        /// Returns a list of RAWG IDs for similar games.
        /// </summary>
        public List<int> GetSuggestedGames(string gameSlugOrId, int limit = 10)
        {
            var apiKey = _configService.RawgApiKey;

            if (string.IsNullOrEmpty(apiKey))
            {
                _logger.Debug("RAWG API key not configured, skipping suggested games lookup");
                return new List<int>();
            }

            var request = Request($"games/{gameSlugOrId}/suggested", apiKey)
                .AddQueryParam("page_size", limit);

            try
            {
                var response = Get<RawgSearchResult>(request);

                if (response.Resource?.Results == null || !response.Resource.Results.Any())
                {
                    _logger.Debug("No suggested games found for '{0}'", gameSlugOrId);
                    return new List<int>();
                }

                var suggestedIds = response.Resource.Results
                    .Select(g => g.Id)
                    .Take(limit)
                    .ToList();

                _logger.Debug("Found {0} suggested games for '{1}'", suggestedIds.Count, gameSlugOrId);
                return suggestedIds;
            }
            catch (HttpException ex)
            {
                _logger.Debug(ex, "Failed to get suggested games from RAWG for '{0}'", gameSlugOrId);
                return new List<int>();
            }
        }

        private static HttpRequestBuilder Request(string path, string apiKey)
        {
            return new HttpRequestBuilder($"{RawgApiBaseUrl}{path}")
                .AddQueryParam("key", apiKey)
                .Accept(HttpAccept.Json);
        }

        private HttpResponse<T> Get<T>(HttpRequestBuilder requestBuilder)
            where T : new()
        {
            var request = requestBuilder.Build();

            _rateLimitService.WaitAndPulse("rawg_api", RateLimitInterval);

            return _httpClient.Get<T>(request);
        }
    }
}
