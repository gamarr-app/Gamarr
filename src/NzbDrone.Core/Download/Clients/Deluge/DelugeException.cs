using System;

namespace NzbDrone.Core.Download.Clients.Deluge
{
    public class DelugeException : DownloadClientException
    {
        public int Code { get; set; }

        /// <summary>
        /// True when Deluge reports the torrent is not in its session
        /// (deluge.error.InvalidTorrentError: "torrent_id ... not in session").
        /// Code 4 is Deluge's generic remote-failure code, so the message is what identifies it.
        /// </summary>
        public bool IsTorrentNotInSession => Message.Contains("InvalidTorrentError", StringComparison.Ordinal) &&
                                             Message.Contains("not in session", StringComparison.Ordinal);

        public DelugeException(string message, int code)
            : base(message + " (code " + code + ")")
        {
            Code = code;
        }
    }
}
