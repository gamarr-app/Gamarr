using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Http;

namespace NzbDrone.Core.MetadataSource.IGDB
{
    /// <summary>
    /// Handles Twitch OAuth authentication for IGDB API.
    /// Tokens are cached and automatically refreshed before expiry.
    /// </summary>
    public interface IIgdbAuthService
    {
        string GetAccessToken();
        void InvalidateAccessToken(string rejectedToken);
        string ClientId { get; }
    }

    public class IgdbAuthService : IIgdbAuthService
    {
        private const string TokenUrl = "https://id.twitch.tv/oauth2/token";

        private readonly object _fetchLock = new object();
        private readonly IConfigService _configService;
        private readonly IHttpClient _httpClient;
        private readonly ICached<IgdbToken> _tokenCache;
        private readonly Logger _logger;

        public IgdbAuthService(
            IConfigService configService,
            IHttpClient httpClient,
            ICacheManager cacheManager,
            Logger logger)
        {
            _configService = configService;
            _httpClient = httpClient;
            _tokenCache = cacheManager.GetCache<IgdbToken>(GetType());
            _logger = logger;
        }

        public string ClientId => MockMetadata.IsEnabled() ? "mock_client_id" : _configService.IgdbClientId;

        public string GetAccessToken()
        {
            // In mock mode, return a fake token to allow mock data to be used
            if (MockMetadata.IsEnabled())
            {
                _logger.Debug("Mock mode enabled, returning fake IGDB access token");
                return "mock_access_token";
            }

            var clientId = _configService.IgdbClientId;
            var clientSecret = _configService.IgdbClientSecret;
            var cacheKey = GetCacheKey(clientId, clientSecret);
            var cachedToken = _tokenCache.Find(cacheKey);

            if (cachedToken != null && !cachedToken.IsExpired)
            {
                return cachedToken.AccessToken;
            }

            lock (_fetchLock)
            {
                // Another thread may have refreshed the token while we waited for the lock
                cachedToken = _tokenCache.Find(cacheKey);
                if (cachedToken != null && !cachedToken.IsExpired)
                {
                    return cachedToken.AccessToken;
                }

                var newToken = FetchNewToken(clientId, clientSecret);
                if (newToken != null)
                {
                    // Refresh 1 hour before expiry (Twitch tokens usually last ~60 days),
                    // but never cache for less than a minute
                    var cacheSeconds = Math.Max(newToken.ExpiresIn - 3600, 60);
                    _tokenCache.Set(cacheKey, newToken, TimeSpan.FromSeconds(cacheSeconds));
                    return newToken.AccessToken;
                }
            }

            _logger.Error("Failed to obtain IGDB access token");
            return null;
        }

        public void InvalidateAccessToken(string rejectedToken)
        {
            lock (_fetchLock)
            {
                var cacheKey = GetCacheKey(_configService.IgdbClientId, _configService.IgdbClientSecret);

                // Another thread may already have replaced the rejected token
                if (_tokenCache.Find(cacheKey)?.AccessToken == rejectedToken)
                {
                    _tokenCache.Remove(cacheKey);
                }
            }
        }

        // A token only works with the client it was issued to, so changing the credentials in
        // settings must not keep serving the previous client's token until it expires.
        private static string GetCacheKey(string clientId, string clientSecret)
        {
            return $"{clientId}:{clientSecret}";
        }

        private IgdbToken FetchNewToken(string clientId, string clientSecret)
        {
            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                _logger.Warn("IGDB credentials not configured. Please set IgdbClientId and IgdbClientSecret in settings.");

                // TODO: Return a demo/placeholder token for development
                return null;
            }

            try
            {
                // Form parameters rather than query params: HttpClient logs
                // the request URL (including its query string) at Trace, so
                // client_id/client_secret would otherwise land in plaintext
                // in any trace log a user shares for support (#186). Twitch's
                // token endpoint accepts the client_credentials grant either
                // way; only the transport changes.
                var requestBuilder = new HttpRequestBuilder(TokenUrl)
                    .Post()
                    .AddFormParameter("client_id", clientId)
                    .AddFormParameter("client_secret", clientSecret)
                    .AddFormParameter("grant_type", "client_credentials");

                var request = requestBuilder.Build();
                var response = _httpClient.Execute(request);

                if (response.HasHttpError)
                {
                    _logger.Error("Failed to fetch IGDB token: {0}", response.Content);
                    return null;
                }

                var token = JsonConvert.DeserializeObject<IgdbToken>(response.Content);
                token.ObtainedAt = DateTime.UtcNow;

                _logger.Debug("Successfully obtained IGDB access token");
                return token;
            }
            catch (Exception ex) when (ex is HttpException or HttpRequestException or WebException or TaskCanceledException)
            {
                // Twitch being unreachable or refusing the credentials is not a fault in Gamarr
                _logger.Warn(ex, "Unable to get an IGDB access token from Twitch. Please check your IGDB credentials.");
                return null;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error fetching IGDB access token");
                return null;
            }
        }
    }

    public class IgdbToken
    {
        [JsonProperty("access_token")]
        public string AccessToken { get; set; }

        [JsonProperty("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonProperty("token_type")]
        public string TokenType { get; set; }

        public DateTime ObtainedAt { get; set; }

        public bool IsExpired => DateTime.UtcNow > ObtainedAt.AddSeconds(ExpiresIn - 300);
    }
}
