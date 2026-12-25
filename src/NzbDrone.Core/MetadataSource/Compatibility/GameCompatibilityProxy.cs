using System;
using System.Net;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Games;
using NzbDrone.Core.MetadataSource.Steam;

namespace NzbDrone.Core.MetadataSource.Compatibility
{
    public interface IProvideGameCompatibility
    {
        GameCompatibility GetCompatibility(int steamAppId, GameCompatibility previous);
    }

    /// <summary>
    /// Steam Deck and ProtonDB ratings. Neither needs a key, and only the
    /// Steam App ID is sent.
    /// </summary>
    public class GameCompatibilityProxy : IProvideGameCompatibility
    {
        private const string SteamDeckReportUrl = "https://store.steampowered.com/saleaction/ajaxgetdeckappcompatibilityreport";
        private const string ProtonDbSummaryUrl = "https://www.protondb.com/api/v1/reports/summaries/";

        private static readonly TimeSpan ProtonDbRateLimit = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

        private readonly IHttpClient _httpClient;
        private readonly IRateLimitService _rateLimitService;
        private readonly Logger _logger;

        public GameCompatibilityProxy(IHttpClient httpClient, IRateLimitService rateLimitService, Logger logger)
        {
            _httpClient = httpClient;
            _rateLimitService = rateLimitService;
            _logger = logger;
        }

        public GameCompatibility GetCompatibility(int steamAppId, GameCompatibility previous)
        {
            // Ratings of another app say nothing about this one
            if (previous != null && previous.SteamAppId > 0 && previous.SteamAppId != steamAppId)
            {
                previous = null;
            }

            var steamDeck = TryFetch("Steam Deck", steamAppId, FetchSteamDeck);
            var protonDb = TryFetch("ProtonDB", steamAppId, FetchProtonDb);

            if (steamDeck == null && protonDb == null)
            {
                return previous;
            }

            return new GameCompatibility
            {
                SteamAppId = steamAppId,
                SteamDeck = steamDeck ?? previous?.SteamDeck ?? SteamDeckCategory.Unknown,
                ProtonDb = protonDb ?? previous?.ProtonDb ?? ProtonDbTier.None
            };
        }

        // Null means the lookup failed, so the caller keeps what it had. These
        // ratings are a nicety from undocumented endpoints: no failure may
        // break the metadata refresh or be reported as an error.
        private T? TryFetch<T>(string source, int steamAppId, Func<int, T?> fetch)
            where T : struct
        {
            try
            {
                return fetch(steamAppId);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed to fetch {0} rating for Steam App ID {1}; keeping the previous one", source, steamAppId);
                return null;
            }
        }

        private SteamDeckCategory? FetchSteamDeck(int steamAppId)
        {
            var request = new HttpRequestBuilder(SteamDeckReportUrl)
                .AddQueryParam("nAppID", steamAppId)
                .Accept(HttpAccept.Json)
                .Build();

            _rateLimitService.WaitAndPulse(SteamStoreProxy.RateLimitKey, SteamStoreProxy.RateLimitInterval);

            var json = JObject.Parse(Get(request).Content);

            if (json["success"]?.Value<int>() != 1)
            {
                return null;
            }

            var results = json["results"];

            // An app Steam doesn't know answers with an empty array instead of
            // an object.
            if (results is JArray)
            {
                return SteamDeckCategory.Unknown;
            }

            var category = results?["resolved_category"]?.Value<int>();

            if (category == null)
            {
                return null;
            }

            return Enum.IsDefined(typeof(SteamDeckCategory), category.Value)
                ? (SteamDeckCategory)category.Value
                : SteamDeckCategory.Unknown;
        }

        private ProtonDbTier? FetchProtonDb(int steamAppId)
        {
            var request = new HttpRequestBuilder($"{ProtonDbSummaryUrl}{steamAppId}.json")
                .Accept(HttpAccept.Json)
                .Build();

            request.RateLimit = ProtonDbRateLimit;
            request.SuppressHttpErrorStatusCodes = new[] { HttpStatusCode.NotFound };

            var response = Get(request);

            // No reports for this game
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return ProtonDbTier.None;
            }

            var tier = JObject.Parse(response.Content)["tier"]?.Value<string>();

            if (tier == null)
            {
                return null;
            }

            // "pending" (too few reports) and any tier added later read as none
            return Enum.TryParse<ProtonDbTier>(tier, true, out var result) && Enum.IsDefined(typeof(ProtonDbTier), result)
                ? result
                : ProtonDbTier.None;
        }

        private HttpResponse Get(HttpRequest request)
        {
            request.LogHttpError = false;
            request.RequestTimeout = RequestTimeout;

            return _httpClient.Get(request);
        }
    }
}
