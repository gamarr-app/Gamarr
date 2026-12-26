using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Games;
using NzbDrone.Core.MetadataSource.Steam.Resource;

namespace NzbDrone.Core.MetadataSource.Steam
{
    /// <summary>
    /// Steam Store API metadata provider.
    /// NO API KEY REQUIRED - works out of the box.
    /// Uses the unofficial but stable Steam Store API endpoints.
    /// </summary>
    public class SteamStoreProxy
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

                return MapDetails(data);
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
                    .Select(SteamGameMapper.MapSearchItem)
                    .ToList();
            }
            catch (HttpException ex)
            {
                _logger.Warn(ex, "Failed to search Steam for '{0}'", CleanseLogMessage.SanitizeLogParam(query));
                return new List<GameMetadata>();
            }
        }

        public GameMetadata GetGameBySteamAppId(int steamAppId)
        {
            return GetGameInfo(steamAppId);
        }

        private GameMetadata MapDetails(SteamGameData data)
        {
            if (data.Fullgame != null && int.TryParse(data.Fullgame.Appid, out var parentSteamAppId))
            {
                _logger.Debug("DLC {0} has parent game: {1} (Steam App ID {2})", data.Name, data.Fullgame.Name, parentSteamAppId);
            }

            var game = SteamGameMapper.Map(data);

            // appdetails returns DLC IDs only; names come from the dlcforapp
            // endpoint (one extra throttled call per base game) so Steam-only
            // games get DLC component slots too.
            if (data.Dlc != null && data.Dlc.Any())
            {
                game.DlcReferences = FetchDlcReferences(data.Steam_Appid);
            }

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
            catch (Exception ex) when (TransportFailure.Is(ex) || ex is JsonException)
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
