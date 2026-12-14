using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.MediaCover
{
    public interface IMediaCoverProxy
    {
        string RegisterUrl(string url);

        string GetUrl(string hash);
        Task<byte[]> GetImage(string hash, CancellationToken cancellationToken = default);
    }

    public class MediaCoverProxy : IMediaCoverProxy
    {
        private readonly IHttpClient _httpClient;
        private readonly IConfigFileProvider _configFileProvider;
        private readonly ICached<string> _cache;
        private readonly Logger _logger;

        public MediaCoverProxy(IHttpClient httpClient, IConfigFileProvider configFileProvider, ICacheManager cacheManager, Logger logger)
        {
            _logger = logger;
            _httpClient = httpClient;
            _configFileProvider = configFileProvider;
            _cache = cacheManager.GetCache<string>(GetType());
        }

        public string RegisterUrl(string url)
        {
            if (url.IsNullOrWhiteSpace())
            {
                return null;
            }

            var hash = url.SHA256Hash();

            _cache.Set(hash, url, TimeSpan.FromHours(24));

            _cache.ClearExpired();

            var fileName = Path.GetFileName(url);
            return _configFileProvider.UrlBase + @"/MediaCoverProxy/" + hash + "/" + fileName;
        }

        public string GetUrl(string hash)
        {
            var result = _cache.Find(hash);

            if (result == null)
            {
                throw new KeyNotFoundException("Url no longer in cache");
            }

            return result;
        }

        public async Task<byte[]> GetImage(string hash, CancellationToken cancellationToken = default)
        {
            var url = GetUrl(hash);

            var request = new HttpRequest(url);

            // HttpClient takes no token, so a client abort can't cancel the fetch itself;
            // WaitAsync lets the request thread stop waiting on it as soon as the caller goes away.
            var fetch = _httpClient.GetAsync(request);

            try
            {
                var response = await fetch.WaitAsync(cancellationToken);

                return response.ResponseData;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Nobody awaits the abandoned fetch now, so a later failure (the image host
                // resetting the connection) would be rethrown unobserved by the finalizer.
                // The browser that wanted the image is gone, so it is only worth a debug line.
                _ = fetch.ContinueWith(
                    t => _logger.Debug(t.Exception, "Image fetch for {0} failed after the request was cancelled", url),
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);

                throw;
            }
        }
    }
}
