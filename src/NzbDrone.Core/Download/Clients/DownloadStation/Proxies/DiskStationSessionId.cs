using System;
using System.Linq;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Download.Clients.DownloadStation.Proxies
{
    /// <summary>
    /// The session id a DiskStation request carries, in its query or its form.
    /// </summary>
    internal static class DiskStationSessionId
    {
        // False when the request carries no session id to replace; signIn is
        // only asked for one when it does.
        public static bool TryReplace(HttpRequestBuilder requestBuilder, Func<string> signIn)
        {
            var inQuery = requestBuilder.QueryParams.Any(p => p.Key == "_sid");
            var inForm = requestBuilder.FormData.Any(f => f.Name == "_sid");

            if (!inQuery && !inForm)
            {
                return false;
            }

            var sid = signIn();

            if (inQuery)
            {
                requestBuilder.AddQueryParam("_sid", sid, true);
            }

            if (inForm)
            {
                requestBuilder.FormData.RemoveAll(f => f.Name == "_sid");
                requestBuilder.AddFormParameter("_sid", sid);
            }

            return true;
        }
    }
}
