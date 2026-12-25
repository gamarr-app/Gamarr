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
using NzbDrone.Core.Games.Collections;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.RAWG.Resource;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.RAWG
{
    public class RawgProxy : IProvideGameInfo, ISearchForNewGame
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

        public GameMetadata GetGameInfoBySteamAppId(int steamAppId)
        {
            // RAWG doesn't support direct Steam lookup; use AggregateGameInfoProxy for Steam games
            return null;
        }

        public GameMetadata GetGameInfoByIgdbId(int igdbId)
        {
            // RAWG doesn't know IGDB IDs
            return null;
        }

        public GameMetadata GetGameInfoByRawgId(int rawgId)
        {
            return GetGameInfo(rawgId);
        }

        public GameMetadata GetGameInfo(int rawgId)
        {
            var apiKey = _configService.RawgApiKey;

            if (string.IsNullOrEmpty(apiKey))
            {
                _logger.Warn("RAWG API key not configured. Please set it in Settings -> General.");
                throw new InvalidOperationException("RAWG API key not configured");
            }

            var request = new HttpRequestBuilder($"{RawgApiBaseUrl}games/{rawgId}")
                .AddQueryParam("key", apiKey)
                .Accept(HttpAccept.Json)
                .Build();

            EnforceRateLimit();
            var response = _httpClient.Get<RawgGameResource>(request);

            if (response.Resource == null)
            {
                throw new GameNotFoundException(rawgId);
            }

            var game = MapRawgGame(response.Resource);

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
            var request = new HttpRequestBuilder($"{RawgApiBaseUrl}games")
                .AddQueryParam("key", apiKey)
                .AddQueryParam("stores", "1") // Steam store ID in RAWG
                .AddQueryParam("search", steamAppId.ToString())
                .AddQueryParam("page_size", 5)
                .Accept(HttpAccept.Json)
                .Build();

            try
            {
                EnforceRateLimit();
                var response = _httpClient.Get<RawgSearchResult>(request);
                var game = response.Resource?.Results?.FirstOrDefault();

                if (game == null)
                {
                    _logger.Debug("No RAWG game found for Steam App ID {0}", steamAppId);
                    return null;
                }

                var metadata = MapRawgGame(game);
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

        public GameCollection GetCollectionInfo(int collectionId)
        {
            // RAWG has no collection entity. Its /games/{id}/game-series endpoint only lists
            // sibling games and offers no stable series id to key a GameCollection on, so
            // there is nothing to look up by id. Null is the IProvideGameInfo "not found"
            // answer, which both callers (AddGameCollectionService, RefreshCollectionService)
            // already handle.
            return null;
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
                    var request = new HttpRequestBuilder($"{RawgApiBaseUrl}games/{id}")
                        .AddQueryParam("key", apiKey)
                        .Accept(HttpAccept.Json)
                        .Build();

                    EnforceRateLimit();
                    var response = _httpClient.Get<RawgGameResource>(request);

                    if (response.Resource != null)
                    {
                        games.Add(MapRawgGame(response.Resource));
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to get game info for RAWG ID {0}", id);
                }
            }

            return games;
        }

        public List<GameMetadata> GetBulkGameInfoByRawgIds(List<int> rawgIds)
        {
            return GetBulkGameInfo(rawgIds);
        }

        public List<GameMetadata> GetBulkGameInfoByIgdbIds(List<int> igdbIds)
        {
            // RAWG doesn't know IGDB IDs
            return new List<GameMetadata>();
        }

        public List<GameMetadata> GetBulkGameInfoBySteamAppIds(List<int> steamAppIds)
        {
            // RAWG doesn't support bulk lookup by Steam App IDs directly
            // Use AggregateGameInfoProxy for Steam-based lookups
            return new List<GameMetadata>();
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

        public HashSet<int> GetChangedGames(DateTime startTime)
        {
            // RAWG doesn't have a changes endpoint
            // Return empty set - games will be refreshed through normal means
            return new HashSet<int>();
        }

        public List<int> GetSimilarGames(string title, int igdbId)
        {
            // For RAWG, get suggested games based on title search
            var slug = FindGameSlug(title);
            if (string.IsNullOrEmpty(slug))
            {
                return new List<int>();
            }

            return GetSuggestedGames(slug, 10);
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

            var requestBuilder = new HttpRequestBuilder($"{RawgApiBaseUrl}games")
                .AddQueryParam("key", apiKey)
                .AddQueryParam("page_size", pageSize)
                .Accept(HttpAccept.Json);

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

            var request = requestBuilder.Build();

            try
            {
                EnforceRateLimit();
                var response = _httpClient.Get<RawgSearchResult>(request);

                if (response.Resource?.Results == null)
                {
                    return new List<GameMetadata>();
                }

                return response.Resource.Results
                    .Select(MapRawgGameBasic)
                    .Where(g => g != null)
                    .ToList();
            }
            catch (HttpException ex)
            {
                _logger.Error(ex, "Failed to search RAWG for '{0}'", CleanseLogMessage.SanitizeLogParam(query));
                return new List<GameMetadata>();
            }
        }

        private GameMetadata MapRawgGame(RawgGameResource resource)
        {
            var game = new GameMetadata
            {
                RawgId = resource.Id,
                Title = resource.Name,
                CleanTitle = resource.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(resource.Name, 0),
                OriginalTitle = resource.Name_Original,
                Overview = resource.Description_Raw ?? StripHtml(resource.Description),
                Website = resource.Website,
                Runtime = resource.Playtime ?? 0,
                Popularity = (float)(resource.Ratings_Count ?? 0),
                Status = GetStatus(resource),
                Year = ParseYear(resource.Released),
                Genres = resource.Genres?.Select(g => g.Name).ToList() ?? new List<string>(),
                Keywords = resource.Tags?.Select(t => t.Name).ToList() ?? new List<string>(),
                Platforms = MapPlatforms(resource.Platforms),
                Developer = resource.Developers?.FirstOrDefault()?.Name,

                // Studio drives the "Developer" column/sort in the UI (same
                // convention as the IGDB mapper)
                Studio = resource.Developers?.FirstOrDefault()?.Name,
                Publisher = resource.Publishers?.FirstOrDefault()?.Name,
                Certification = resource.Esrb_Rating?.Name,
                LastInfoSync = DateTime.UtcNow
            };

            // Set release dates
            if (DateTime.TryParse(resource.Released, out var releaseDate))
            {
                game.PhysicalRelease = releaseDate;
                game.DigitalRelease = releaseDate;
            }

            // Set ratings
            if (resource.Rating.HasValue)
            {
                game.Ratings = new Ratings
                {
                    Igdb = new RatingChild
                    {
                        Value = (decimal)(resource.Rating.Value * 20), // Convert 0-5 to 0-100
                        Votes = resource.Ratings_Count ?? 0,
                        Type = RatingType.User
                    }
                };
                game.AggregatedRating = resource.Rating.Value * 20;
                game.AggregatedRatingCount = resource.Ratings_Count;
            }

            // Set Metacritic if available
            if (resource.Metacritic.HasValue)
            {
                game.Ratings ??= new Ratings();
                game.Ratings.Metacritic = new RatingChild
                {
                    Value = resource.Metacritic.Value,
                    Type = RatingType.Critic
                };
            }

            // Set images
            // Note: RAWG only has Background_Image which is landscape-oriented
            // Don't use it as poster since it will look stretched in vertical poster containers
            game.Images = new List<MediaCover.MediaCover>();

            if (!string.IsNullOrEmpty(resource.Background_Image))
            {
                game.Images.Add(new MediaCover.MediaCover
                {
                    RemoteUrl = resource.Background_Image,
                    CoverType = MediaCoverTypes.Fanart
                });
            }

            // Add screenshots
            if (resource.Short_Screenshots != null)
            {
                foreach (var screenshot in resource.Short_Screenshots.Take(5))
                {
                    game.Images.Add(new MediaCover.MediaCover
                    {
                        RemoteUrl = screenshot.Image,
                        CoverType = MediaCoverTypes.Screenshot
                    });
                }
            }

            return game;
        }

        private GameMetadata MapRawgGameBasic(RawgGameResource resource)
        {
            if (resource == null)
            {
                return null;
            }

            var game = new GameMetadata
            {
                RawgId = resource.Id,
                Title = resource.Name,
                CleanTitle = resource.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(resource.Name, 0),
                Year = ParseYear(resource.Released),
                Genres = resource.Genres?.Select(g => g.Name).ToList() ?? new List<string>(),
                Platforms = MapPlatforms(resource.Platforms),
                Status = GetStatus(resource)
            };

            if (DateTime.TryParse(resource.Released, out var releaseDate))
            {
                game.PhysicalRelease = releaseDate;
            }

            if (resource.Rating.HasValue)
            {
                game.Ratings = new Ratings
                {
                    Igdb = new RatingChild
                    {
                        Value = (decimal)(resource.Rating.Value * 20),
                        Votes = resource.Ratings_Count ?? 0,
                        Type = RatingType.User
                    }
                };
            }

            // Note: RAWG only has Background_Image which is landscape-oriented
            // Use it as fanart, not poster, since it will look stretched in vertical poster containers
            if (!string.IsNullOrEmpty(resource.Background_Image))
            {
                game.Images = new List<MediaCover.MediaCover>
                {
                    new MediaCover.MediaCover
                    {
                        RemoteUrl = resource.Background_Image,
                        CoverType = MediaCoverTypes.Fanart
                    }
                };
            }

            return game;
        }

        private List<GamePlatform> MapPlatforms(List<RawgPlatformWrapper> platforms)
        {
            if (platforms == null)
            {
                return new List<GamePlatform>();
            }

            return platforms
                .Where(p => p.Platform != null)
                .Select(p => new GamePlatform
                {
                    RawgId = p.Platform.Id,
                    Name = p.Platform.Name,
                    Abbreviation = p.Platform.Slug,
                    Family = MapPlatformFamily(p.Platform.Slug)
                })
                .ToList();
        }

        private PlatformFamily MapPlatformFamily(string slug)
        {
            if (string.IsNullOrEmpty(slug))
            {
                return PlatformFamily.Unknown;
            }

            slug = slug.ToLower();

            if (slug.Contains("pc") || slug.Contains("windows"))
            {
                return PlatformFamily.PC;
            }

            if (slug.Contains("linux"))
            {
                return PlatformFamily.Linux;
            }

            if (slug.Contains("mac") || slug.Contains("macos"))
            {
                return PlatformFamily.Mac;
            }

            if (slug == "playstation5")
            {
                return PlatformFamily.SonyPS5;
            }

            if (slug == "playstation4")
            {
                return PlatformFamily.SonyPS4;
            }

            if (slug.Contains("playstation") || slug.Contains("ps"))
            {
                return PlatformFamily.PlayStation;
            }

            if (slug.Contains("xbox"))
            {
                return PlatformFamily.Xbox;
            }

            // Must precede the plain "switch" test: RAWG's slug is
            // "nintendo-switch-2" and would otherwise land on Switch 1.
            if (slug.Contains("switch-2") || slug.Contains("switch2"))
            {
                return PlatformFamily.NintendoSwitch2;
            }

            if (slug.Contains("switch"))
            {
                return PlatformFamily.NintendoSwitch;
            }

            if (slug.Contains("wii-u") || slug.Contains("wiiu"))
            {
                return PlatformFamily.NintendoWiiU;
            }

            if (slug.Contains("wii"))
            {
                return PlatformFamily.NintendoWii;
            }

            if (slug.Contains("3ds"))
            {
                return PlatformFamily.Nintendo3DS;
            }

            if (slug.Contains("nintendo-ds") || slug.Contains("nds"))
            {
                return PlatformFamily.NintendoDS;
            }

            if (slug.Contains("game-boy-advance") || slug.Contains("gba"))
            {
                return PlatformFamily.NintendoGBA;
            }

            if (slug.Contains("game-boy-color") || slug.Contains("gbc"))
            {
                return PlatformFamily.NintendoGBC;
            }

            if (slug.Contains("game-boy") || slug.Contains("gb"))
            {
                return PlatformFamily.NintendoGB;
            }

            if (slug.Contains("nintendo"))
            {
                return PlatformFamily.Nintendo;
            }

            if (slug.Contains("ios") || slug.Contains("android"))
            {
                return PlatformFamily.Mobile;
            }

            return PlatformFamily.Unknown;
        }

        private GameStatusType GetStatus(RawgGameResource resource)
        {
            if (resource.Tba)
            {
                return GameStatusType.TBA;
            }

            if (!string.IsNullOrEmpty(resource.Released) &&
                DateTime.TryParse(resource.Released, out var releaseDate))
            {
                return releaseDate <= DateTime.UtcNow ? GameStatusType.Released : GameStatusType.Announced;
            }

            return GameStatusType.Released;
        }

        private int ParseYear(string released)
        {
            if (string.IsNullOrEmpty(released))
            {
                return 0;
            }

            if (DateTime.TryParse(released, out var date))
            {
                return date.Year;
            }

            return 0;
        }

        private string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return string.Empty;
            }

            return System.Text.RegularExpressions.Regex.Replace(html, "<.*?>", string.Empty);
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

            var request = new HttpRequestBuilder($"{RawgApiBaseUrl}games/{gameSlugOrId}/suggested")
                .AddQueryParam("key", apiKey)
                .AddQueryParam("page_size", limit)
                .Accept(HttpAccept.Json)
                .Build();

            try
            {
                EnforceRateLimit();
                var response = _httpClient.Get<RawgSearchResult>(request);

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

        /// <summary>
        /// Search RAWG for a game by title and return its slug for use with other endpoints.
        /// </summary>
        public string FindGameSlug(string title)
        {
            var apiKey = _configService.RawgApiKey;

            if (string.IsNullOrEmpty(apiKey))
            {
                return null;
            }

            var request = new HttpRequestBuilder($"{RawgApiBaseUrl}games")
                .AddQueryParam("key", apiKey)
                .AddQueryParam("search", title)
                .AddQueryParam("search_precise", "true")
                .AddQueryParam("page_size", 1)
                .Accept(HttpAccept.Json)
                .Build();

            try
            {
                EnforceRateLimit();
                var response = _httpClient.Get<RawgSearchResult>(request);
                var game = response.Resource?.Results?.FirstOrDefault();
                return game?.Slug;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed to find RAWG slug for '{0}'", title);
                return null;
            }
        }

        private void EnforceRateLimit()
        {
            _rateLimitService.WaitAndPulse("rawg_api", RateLimitInterval);
        }
    }
}
