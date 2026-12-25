using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using FluentValidation.Results;
using Newtonsoft.Json;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Localization;

namespace NzbDrone.Core.Notifications.RomM
{
    public interface IRomMProxy
    {
        bool StartQuickScan(RomMSettings settings);
        ValidationFailure Test(RomMSettings settings);
    }

    public class RomMProxy : IRomMProxy
    {
        // POST /api/tasks/scan, the only way to start a scan without a browser session, is new in 5.4.0
        private static readonly Version MinimumVersion = new (5, 4);
        private static readonly Regex VersionRegex = new (@"^\d+\.\d+", RegexOptions.Compiled);

        private readonly IHttpClient _httpClient;
        private readonly ILocalizationService _localizationService;
        private readonly Logger _logger;

        public RomMProxy(IHttpClient httpClient, ILocalizationService localizationService, Logger logger)
        {
            _httpClient = httpClient;
            _localizationService = localizationService;
            _logger = logger;
        }

        public bool StartQuickScan(RomMSettings settings)
        {
            var requestBuilder = BuildRequest(settings, "/api/tasks/scan").Post();

            // RomM refuses a second library scan while one is queued or running
            requestBuilder.SuppressHttpErrorStatusCodes = new[] { HttpStatusCode.Conflict };

            var request = Authenticate(requestBuilder, settings).Build();
            request.Headers.ContentType = "application/json";
            request.SetContent(new { Type = "quick" }.ToJson());

            var response = Execute(request);

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return false;
            }

            EnsureStatus(response, HttpStatusCode.Accepted);

            return true;
        }

        public ValidationFailure Test(RomMSettings settings)
        {
            try
            {
                var version = GetVersion(settings);
                var match = VersionRegex.Match(version);

                // Development builds carry no number; the permission check below still applies to them
                if (match.Success && Version.Parse(match.Value) < MinimumVersion)
                {
                    return new ValidationFailure("Host", _localizationService.GetLocalizedString("NotificationsRomMValidationUnsupportedVersion", new Dictionary<string, object> { { "version", version }, { "minimumVersion", MinimumVersion.ToString() } }));
                }

                CheckScanPermission(settings);
            }
            catch (RomMException ex) when (ex.InnerException is HttpException { Response.StatusCode: HttpStatusCode.Forbidden })
            {
                _logger.Warn(ex, "RomM access token may not run tasks");
                return new ValidationFailure("AccessToken", _localizationService.GetLocalizedString("NotificationsRomMValidationMissingPermission"));
            }
            catch (RomMException ex) when (ex.InnerException is HttpException { Response.StatusCode: HttpStatusCode.Unauthorized })
            {
                _logger.Warn(ex, "RomM rejected the access token");
                return new ValidationFailure("AccessToken", _localizationService.GetLocalizedString("NotificationsRomMValidationInvalidAccessToken"));
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to connect to RomM");
                return new ValidationFailure("Host", _localizationService.GetLocalizedString("NotificationsValidationUnableToConnect", new Dictionary<string, object> { { "exceptionMessage", ex.Message } }));
            }

            return null;
        }

        private string GetVersion(RomMSettings settings)
        {
            // The heartbeat is public, so no token is sent
            var response = Execute(BuildRequest(settings, "/api/heartbeat").Build());

            EnsureStatus(response, HttpStatusCode.OK);

            try
            {
                var version = Json.Deserialize<RomMHeartbeat>(response.Content)?.System?.Version;

                if (version != null)
                {
                    return version;
                }
            }
            catch (JsonException ex)
            {
                throw new RomMException("The server at {0} did not answer like RomM", ex, response.Request.Url);
            }

            throw new RomMException("The server at {0} did not answer like RomM", response.Request.Url);
        }

        private void CheckScanPermission(RomMSettings settings)
        {
            // Listing tasks needs the same tasks.run scope as starting a scan, without starting one
            var response = Execute(Authenticate(BuildRequest(settings, "/api/tasks"), settings).Build());

            EnsureStatus(response, HttpStatusCode.OK);
        }

        private HttpRequestBuilder BuildRequest(RomMSettings settings, string resource)
        {
            return new HttpRequestBuilder(settings.UseSsl, settings.Host, settings.Port, settings.UrlBase)
                .Resource(resource)
                .Accept(HttpAccept.Json);
        }

        private HttpRequestBuilder Authenticate(HttpRequestBuilder requestBuilder, RomMSettings settings)
        {
            return requestBuilder.SetHeader("Authorization", $"Bearer {settings.AccessToken}");
        }

        private HttpResponse Execute(HttpRequest request)
        {
            try
            {
                return _httpClient.Execute(request);
            }
            catch (HttpException ex)
            {
                throw new RomMException("RomM request failed: {0}", ex, ex.Message);
            }
            catch (HttpRequestException ex)
            {
                throw new RomMException("Unable to reach RomM: {0}", ex, ex.Message);
            }
        }

        private void EnsureStatus(HttpResponse response, HttpStatusCode expected)
        {
            // Redirects are not followed and are not HTTP errors, so they would otherwise pass as success
            if (response.StatusCode != expected)
            {
                throw new RomMException("Unexpected response {0} from {1}, check the host, port, SSL and URL Base settings", (int)response.StatusCode, response.Request.Url);
            }
        }
    }
}
