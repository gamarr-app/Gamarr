using System;

namespace NzbDrone.Core.Download.Clients
{
    /// <summary>
    /// The download client was reachable and answered, but declined to add this particular
    /// release (typically a duplicate or an invalid .torrent/.nzb). Proxies throw this because
    /// they have no release to hand; DownloadService, which does, converts it into a
    /// DownloadClientRejectedReleaseException so every grab path treats it as a failed grab of
    /// that release rather than an unhandled client fault.
    /// </summary>
    public class DownloadClientRefusedReleaseException : DownloadClientException
    {
        public DownloadClientRefusedReleaseException(string message, params object[] args)
            : base(message, args)
        {
        }

        public DownloadClientRefusedReleaseException(string message)
            : base(message)
        {
        }

        public DownloadClientRefusedReleaseException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
