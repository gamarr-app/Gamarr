using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource
{
    /// <summary>
    /// A metadata source being unreachable, slow or erroring is expected;
    /// anything else thrown while asking it is a bug of ours.
    /// </summary>
    internal static class TransportFailure
    {
        public static bool Is(Exception ex)
        {
            return ex is HttpException or HttpRequestException or WebException or TaskCanceledException;
        }
    }
}
