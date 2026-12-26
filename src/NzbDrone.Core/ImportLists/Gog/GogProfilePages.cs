using System;
using System.Collections.Generic;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.ImportLists.Gog
{
    internal static class GogProfilePages
    {
        // Paging stops early on the first non-full page.
        public static ImportListPageableRequestChain Build(string username, string path, HttpAccept accept, int maxPages)
        {
            var pageableRequests = new ImportListPageableRequestChain();

            var escapedUsername = Uri.EscapeDataString(username.Trim());

            var requests = new List<ImportListRequest>();

            for (var page = 1; page <= maxPages; page++)
            {
                var url = $"https://www.gog.com/u/{escapedUsername}/{path}?page={page}";
                var request = new ImportListRequest(url, accept);

                // Let non-2xx responses through so the parser can raise a clear
                // "profile is private / does not exist" error.
                request.HttpRequest.SuppressHttpError = true;

                requests.Add(request);
            }

            pageableRequests.Add(requests);

            return pageableRequests;
        }
    }
}
