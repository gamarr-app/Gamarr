using System;

namespace NzbDrone.Core.Download.Clients.RTorrent
{
    public class RTorrentException : DownloadClientException
    {
        public int FaultCode { get; }
        public string FaultString { get; }

        /// <summary>
        /// True when rTorrent reports it has no download with the requested info-hash
        /// ("Could not find info-hash." up to 0.9.8, "info-hash not found" in newer versions). The fault code (-501) is shared by all input errors,
        /// so the fault string is what identifies it.
        /// </summary>
        public bool IsInfoHashNotFound => FaultString != null &&
                                          (FaultString.Contains("Could not find info-hash", StringComparison.OrdinalIgnoreCase) ||
                                           FaultString.Contains("info-hash not found", StringComparison.OrdinalIgnoreCase));

        public RTorrentException(int faultCode, string faultString)
            : base($"rTorrent returned error code {faultCode}: {faultString}")
        {
            FaultCode = faultCode;
            FaultString = faultString;
        }
    }
}
