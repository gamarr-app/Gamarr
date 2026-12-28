using System;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Download
{
    /// <summary>
    /// What an indexer answered a failed download with, short enough to show.
    /// </summary>
    internal static class IndexerResponseDetail
    {
        private const int MaxResponseDetailLength = 200;

        private static readonly Regex CollapseWhitespace = new Regex(@"\s+", RegexOptions.Compiled);

        // "Downloading torrent failed" on its own sends the user to the log for the one detail
        // that explains it. The indexer proxy puts its real reason in the response body — a
        // Prowlarr 500 says which part of its definition stopped matching, for instance — so
        // carry a trimmed copy of that into the message the UI and API actually show.
        public static string Describe(HttpException ex)
        {
            var status = ex.Response != null ? $": {(int)ex.Response.StatusCode} {ex.Response.StatusCode}" : string.Empty;

            string content = null;

            try
            {
                content = ex.Response?.Content;
            }
            catch
            {
                // A non-text body is no reason to lose the status code below.
            }

            if (content.IsNullOrWhiteSpace())
            {
                return status;
            }

            content = CollapseWhitespace.Replace(content.Trim(), " ");

            if (content.Length > MaxResponseDetailLength)
            {
                content = string.Concat(content.AsSpan(0, MaxResponseDetailLength), "...");
            }

            return $"{status} - {content}";
        }
    }
}
