using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.Steam.Resource;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.Steam
{
    /// <summary>
    /// Steam Store API metadata provider.
    /// NO API KEY REQUIRED - works out of the box.
    /// Uses the unofficial but stable Steam Store API endpoints.
    /// </summary>
    public class SteamStoreProxy : ISearchForNewGame
    {
        // Shared by everything that asks the Steam store
        internal const string RateLimitKey = "steam_store";

        // Steam has undocumented rate limits; keep requests to 1 per second
        internal static readonly TimeSpan RateLimitInterval = TimeSpan.FromSeconds(1);

        private const string StoreApiBaseUrl = "https://store.steampowered.com/api/";

        private readonly IHttpClient _httpClient;
        private readonly IGameService _gameService;
        private readonly IRateLimitService _rateLimitService;
        private readonly Logger _logger;

        public SteamStoreProxy(
            IHttpClient httpClient,
            IGameService gameService,
            IRateLimitService rateLimitService,
            Logger logger)
        {
            _httpClient = httpClient;
            _gameService = gameService;
            _rateLimitService = rateLimitService;
            _logger = logger;
        }

        public GameMetadata GetGameInfo(int steamAppId)
        {
            _logger.Debug("Fetching Steam game info for App ID {0}", steamAppId);

            var request = new HttpRequestBuilder($"{StoreApiBaseUrl}appdetails")
                .AddQueryParam("appids", steamAppId)
                .AddQueryParam("l", "english")
                .Accept(HttpAccept.Json)
                .Build();

            try
            {
                EnforceRateLimit();
                var response = _httpClient.Get(request);
                var json = JObject.Parse(response.Content);

                var appData = json[steamAppId.ToString()] ?? FindAppDataByInnerId(json, steamAppId);
                if (appData?["success"]?.Value<bool>() != true)
                {
                    _logger.Warn("Steam returned no data for App ID {0}", steamAppId);
                    return null;
                }

                var data = appData["data"]?.ToObject<SteamGameData>();
                if (data == null || (data.Type != "game" && data.Type != "dlc"))
                {
                    _logger.Debug("Steam App ID {0} is not a game or DLC (type: {1})", steamAppId, data?.Type);
                    return null;
                }

                return MapSteamGame(data);
            }
            catch (HttpException ex)
            {
                _logger.Warn(ex, "Failed to fetch Steam game info for App ID {0}", steamAppId);
                return null;
            }
        }

        // Steam does not always key the appdetails response by the id that was
        // requested; it sometimes uses a related id, such as one of the app's DLC.
        // The requested id is still carried inside the payload, so match on that.
        private static JToken FindAppDataByInnerId(JObject json, int steamAppId)
        {
            return json.Properties()
                .Select(property => property.Value)
                .FirstOrDefault(value => value?["data"]?["steam_appid"]?.Value<int>() == steamAppId);
        }

        public List<Game> SearchForNewGame(string title)
        {
            _logger.Debug("Searching Steam for '{0}'", CleanseLogMessage.SanitizeLogParam(title));

            var results = SearchGames(title);

            return results.Select(metadata =>
            {
                var existingGame = _gameService.FindBySteamAppId(metadata.SteamAppId);
                return existingGame ?? new Game { GameMetadata = metadata };
            }).ToList();
        }

        public List<GameMetadata> SearchGames(string query, int limit = 15)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return new List<GameMetadata>();
            }

            var request = new HttpRequestBuilder($"{StoreApiBaseUrl}storesearch/")
                .AddQueryParam("term", query)
                .AddQueryParam("l", "english")
                .AddQueryParam("cc", "US")
                .Accept(HttpAccept.Json)
                .Build();

            try
            {
                EnforceRateLimit();
                var response = _httpClient.Get<SteamSearchResponse>(request);

                if (response.Resource?.Items == null || !response.Resource.Items.Any())
                {
                    _logger.Debug("No results from Steam store search for '{0}'", CleanseLogMessage.SanitizeLogParam(query));
                    return new List<GameMetadata>();
                }

                return response.Resource.Items
                    .Where(item => item.Type == "app" || item.Type == "game")
                    .Where(item => !IsNonGameContent(item.Name))
                    .Take(limit)
                    .Select(MapSearchItem)
                    .ToList();
            }
            catch (HttpException ex)
            {
                _logger.Warn(ex, "Failed to search Steam for '{0}'", CleanseLogMessage.SanitizeLogParam(query));
                return new List<GameMetadata>();
            }
        }

        private GameMetadata MapSearchItem(SteamSearchItem item)
        {
            var metadata = new GameMetadata
            {
                SteamAppId = item.Id,
                Title = item.Name,
                CleanTitle = item.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(item.Name, item.Id),
                Platforms = MapPlatforms(item.Platforms),
                Status = GameStatusType.Released,
                LastInfoSync = DateTime.UtcNow,
                GameType = GameType.MainGame,
                Genres = new List<string>(),
                Ratings = new Ratings(),
                Images = new List<MediaCover.MediaCover>()
            };

            if (!string.IsNullOrEmpty(item.Metascore) && int.TryParse(item.Metascore, out var metascore) && metascore > 0)
            {
                metadata.Ratings.Metacritic = new RatingChild
                {
                    Value = metascore,
                    Type = RatingType.Critic
                };
            }

            var newCdnPoster = $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{item.Id}/library_600x900.jpg";
            var oldCdnPoster = $"https://steamcdn-a.akamaihd.net/steam/apps/{item.Id}/library_600x900.jpg";
            metadata.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, newCdnPoster));
            metadata.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, oldCdnPoster));

            if (!string.IsNullOrEmpty(item.TinyImage))
            {
                metadata.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, item.TinyImage));
            }

            return metadata;
        }

        public GameMetadata GetGameBySteamAppId(int steamAppId)
        {
            return GetGameInfo(steamAppId);
        }

        public GameMetadata MapGameToIgdbGame(GameMetadata game)
        {
            // Steam doesn't have IGDB IDs, just return the game as-is
            return game;
        }

        // dlcforapp returns every visible DLC's id + name in a single call,
        // unlike appdetails which lists bare ids (and would need one request
        // per DLC to resolve names — the N+1 the 1 req/sec throttle forbids).
        //
        // Returns null when the fetch failed, so the caller can tell "Steam
        // could not be reached" from "this game genuinely has no DLC" (an empty
        // list). A null leaves DlcReferences unset, and the refresh keeps the
        // DLC data it already had instead of reading the outage as no DLC.
        private List<DlcReference> FetchDlcReferences(int steamAppId)
        {
            var request = new HttpRequestBuilder($"{StoreApiBaseUrl}dlcforapp/")
                .AddQueryParam("appid", steamAppId)
                .Accept(HttpAccept.Json)
                .Build();

            try
            {
                EnforceRateLimit();
                var response = _httpClient.Get(request);

                return ParseDlcForApp(response.Content);
            }
            catch (Exception ex) when (ex is HttpException or HttpRequestException or WebException or TaskCanceledException or JsonException)
            {
                _logger.Warn(ex, "Failed to fetch DLC names for Steam App ID {0}; keeping previous DLC data", steamAppId);
                return null;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unexpected error fetching DLC names for Steam App ID {0}; keeping previous DLC data", steamAppId);
                return null;
            }
        }

        internal static List<DlcReference> ParseDlcForApp(string json)
        {
            var parsed = JObject.Parse(json);

            if (parsed["status"]?.Value<int>() != 1 || parsed["dlc"] is not JArray dlcArray)
            {
                return new List<DlcReference>();
            }

            return dlcArray
                .Select(d => new DlcReference(d["id"]?.Value<int>() ?? 0, d["name"]?.Value<string>(), DlcReference.SteamSource))
                .Where(d => d.Id > 0 && !string.IsNullOrWhiteSpace(d.Name))
                .ToList();
        }

        private GameMetadata MapSteamGame(SteamGameData data)
        {
            var game = new GameMetadata
            {
                SteamAppId = data.Steam_Appid,
                Title = data.Name,
                CleanTitle = data.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(data.Name, data.Steam_Appid),
                Overview = StripHtml(data.About_The_Game ?? data.Detailed_Description ?? data.Short_Description),
                Website = data.Website,
                Status = GetStatus(data.Release_Date),
                Year = ParseYear(data.Release_Date?.Date),
                Genres = data.Genres?.Select(g => g.Description).ToList() ?? new List<string>(),
                Platforms = MapPlatforms(data.Platforms),
                Developer = data.Developers?.FirstOrDefault(),

                // Studio drives the "Developer" column/sort in the UI (same
                // convention as the IGDB mapper)
                Studio = data.Developers?.FirstOrDefault(),
                Publisher = data.Publishers?.FirstOrDefault(),
                Certification = MapAgeRating(data.Required_Age),
                LastInfoSync = DateTime.UtcNow,
                GameType = MapGameType(data.Type)
            };

            // Set parent game info for DLCs
            if (data.Fullgame != null && !string.IsNullOrEmpty(data.Fullgame.Appid))
            {
                if (int.TryParse(data.Fullgame.Appid, out var parentSteamAppId))
                {
                    _logger.Debug("DLC {0} has parent game: {1} (Steam App ID {2})", data.Name, data.Fullgame.Name, parentSteamAppId);
                }
            }

            // Parse release date
            if (data.Release_Date != null && !string.IsNullOrEmpty(data.Release_Date.Date))
            {
                var releaseDate = ParseReleaseDate(data.Release_Date.Date);
                if (releaseDate.HasValue)
                {
                    game.PhysicalRelease = releaseDate.Value;
                    game.DigitalRelease = releaseDate.Value;
                }
            }

            // Set DLC IDs if this is a base game. appdetails returns IDs only;
            // names come from the dlcforapp endpoint (one extra throttled call
            // per base game) so Steam-only games get DLC component slots too.
            if (data.Dlc != null && data.Dlc.Any())
            {
                game.SteamDlcIds = data.Dlc.ToList();
                game.DlcReferences = FetchDlcReferences(data.Steam_Appid);
            }

            // Set ratings - only Metacritic since Steam doesn't have IGDB ratings
            game.Ratings = new Ratings();

            if (data.Metacritic != null && data.Metacritic.Score > 0)
            {
                game.Ratings.Metacritic = new RatingChild
                {
                    Value = data.Metacritic.Score,
                    Type = RatingType.Critic
                };
            }

            // Set images
            game.Images = new List<MediaCover.MediaCover>();

            // Try multiple CDN URLs for the vertical poster (library_600x900)
            // New CDN for recent games, old CDN for older games
            var newCdnPoster = $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{data.Steam_Appid}/library_600x900.jpg";
            var oldCdnPoster = $"https://steamcdn-a.akamaihd.net/steam/apps/{data.Steam_Appid}/library_600x900.jpg";
            game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, newCdnPoster));
            game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, oldCdnPoster));

            // For DLCs, use parent game's poster as fallback (DLCs often lack vertical posters)
            if (data.Fullgame != null && int.TryParse(data.Fullgame.Appid, out var parentAppId))
            {
                var parentPoster = $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{parentAppId}/library_600x900.jpg";
                game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, parentPoster));
            }

            // Add header image from API response as last resort fallback (horizontal 460x215)
            if (!string.IsNullOrEmpty(data.Header_Image))
            {
                game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, data.Header_Image));
            }

            // Use background as fanart
            if (!string.IsNullOrEmpty(data.Background_Raw ?? data.Background))
            {
                game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Fanart, data.Background_Raw ?? data.Background));
            }

            if (data.Screenshots != null)
            {
                foreach (var screenshot in data.Screenshots.Take(5))
                {
                    game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Screenshot, screenshot.Path_Full));
                }
            }

            return game;
        }

        private List<GamePlatform> MapPlatforms(SteamPlatforms platforms)
        {
            var result = new List<GamePlatform>();

            if (platforms == null)
            {
                return result;
            }

            if (platforms.Windows)
            {
                result.Add(new GamePlatform
                {
                    Name = "PC (Windows)",
                    Abbreviation = "win",
                    Family = PlatformFamily.PC
                });
            }

            if (platforms.Mac)
            {
                result.Add(new GamePlatform
                {
                    Name = "Mac",
                    Abbreviation = "mac",
                    Family = PlatformFamily.Mac
                });
            }

            if (platforms.Linux)
            {
                result.Add(new GamePlatform
                {
                    Name = "Linux",
                    Abbreviation = "linux",
                    Family = PlatformFamily.Linux
                });
            }

            return result;
        }

        private GameStatusType GetStatus(SteamReleaseDate releaseDate)
        {
            if (releaseDate == null)
            {
                return GameStatusType.Released;
            }

            if (releaseDate.Coming_Soon)
            {
                return GameStatusType.Announced;
            }

            return GameStatusType.Released;
        }

        private int ParseYear(string dateString)
        {
            if (string.IsNullOrEmpty(dateString))
            {
                return 0;
            }

            var date = ParseReleaseDate(dateString);
            return date?.Year ?? 0;
        }

        private DateTime? ParseReleaseDate(string dateString)
        {
            if (string.IsNullOrEmpty(dateString))
            {
                return null;
            }

            string[] formats =
            {
                "MMM d, yyyy",
                "MMMM d, yyyy",
                "MMM dd, yyyy",
                "MMMM dd, yyyy",
                "d MMM, yyyy",
                "dd MMM, yyyy",
                "yyyy"
            };

            foreach (var format in formats)
            {
                if (DateTime.TryParseExact(
                    dateString,
                    format,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var result))
                {
                    return result;
                }
            }

            if (DateTime.TryParse(
                dateString,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var generalResult))
            {
                return generalResult;
            }

            var yearMatch = Regex.Match(dateString, @"\b(19|20)\d{2}\b");
            if (yearMatch.Success && int.TryParse(yearMatch.Value, out var year))
            {
                return new DateTime(year, 1, 1);
            }

            return null;
        }

        private string MapAgeRating(int requiredAge)
        {
            return requiredAge switch
            {
                0 => null,
                3 => "ESRB-E",
                7 => "ESRB-E",
                10 => "ESRB-E10+",
                13 => "ESRB-T",
                16 => "ESRB-T",
                17 => "ESRB-M",
                18 => "ESRB-AO",
                _ => requiredAge >= 18 ? "ESRB-M" : null
            };
        }

        private GameType MapGameType(string steamType)
        {
            if (string.IsNullOrEmpty(steamType))
            {
                return GameType.MainGame;
            }

            return steamType.ToLowerInvariant() switch
            {
                "game" => GameType.MainGame,
                "dlc" => GameType.DlcAddon,

                // GameType has no Demo member: demo-ness is modelled as ReleaseContentType.Demo on
                // releases (DemoBuildSpecification), not on metadata. A Steam demo is its own appid
                // and is only reachable here by an explicit lookup, so it is recorded as a
                // MainGame entry; adding a metadata-level Demo type would need a schema and UI
                // change that is out of scope for this mapping.
                "demo" => GameType.MainGame,
                "advertising" => GameType.MainGame,
                "mod" => GameType.Mod,
                "video" => GameType.MainGame, // Should be filtered out earlier
                "music" => GameType.MainGame, // Should be filtered out earlier
                _ => GameType.MainGame
            };
        }

        private string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return string.Empty;
            }

            var result = Regex.Replace(html, "<.*?>", string.Empty);
            result = System.Net.WebUtility.HtmlDecode(result);
            result = Regex.Replace(result, @"\s+", " ").Trim();

            return result;
        }

        private void EnforceRateLimit()
        {
            _rateLimitService.WaitAndPulse(RateLimitKey, RateLimitInterval);
        }

        private bool IsNonGameContent(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return false;
            }

            var lowerTitle = title.ToLowerInvariant();

            // Filter out soundtracks, artbooks, DLC, mods, and other non-game content
            string[] excludePatterns =
            {
                "soundtrack",
                "original score",
                "ost",
                "artbook",
                "art book",
                "art of ",
                "digital artbook",
                "digital art book",
                "wallpaper",
                "strategy guide",
                "guidebook",
                "upgrade edition",
                "upgrade pack",
                "season pass",
                "expansion pass",
                "dlc pack",
                "bonus content",
                "pre-order bonus",
                "preorder bonus",
                " - update",
                " - mod",
                "dedicated server"
            };

            return excludePatterns.Any(pattern => lowerTitle.Contains(pattern));
        }
    }
}
