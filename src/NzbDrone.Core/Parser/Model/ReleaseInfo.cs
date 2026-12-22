using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;
using NzbDrone.Core.Download.Pending;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Languages;

namespace NzbDrone.Core.Parser.Model
{
    public class ReleaseInfo
    {
        public ReleaseInfo()
        {
            Languages = new List<Language>();
        }

        public string Guid { get; set; }
        public string Title { get; set; }
        public long Size { get; set; }
        public string DownloadUrl { get; set; }
        public string InfoUrl { get; set; }
        public string CommentUrl { get; set; }
        public int IndexerId { get; set; }
        public string Indexer { get; set; }
        public int IndexerPriority { get; set; }
        public DownloadProtocol DownloadProtocol { get; set; }

        /// <summary>
        /// Primary identifier - Steam App ID
        /// </summary>
        public int SteamAppId { get; set; }

        /// <summary>
        /// Secondary identifier - IGDB ID (for additional metadata)
        /// </summary>
        public int IgdbId { get; set; }

        public DateTime PublishDate { get; set; }

        public string Origin { get; set; }
        public string Source { get; set; }
        public string Container { get; set; }
        public string Codec { get; set; }
        public string Resolution { get; set; }

        public List<Language> Languages { get; set; }

        [JsonIgnore]
        public IndexerFlags IndexerFlags { get; set; }

        // Used to track pending releases that are being reprocessed
        [JsonIgnore]
        public PendingReleaseReason? PendingReleaseReason { get; set; }

        // How a pending release first arrived. It is judged again on every RSS sync, and without
        // this a pushed release came back as an RSS result: it lost what a push is allowed
        // (a platform it does not name, an indexer that is blocked) and was dropped from pending
        // as "rejected", with nothing in the queue or the history to say so.
        [JsonIgnore]
        public ReleaseSourceType? PendingReleaseSource { get; set; }

        // A release that carries only a magnet is handed straight to the download client and
        // never touches the indexer, so the indexer's failure state says nothing about whether
        // the grab can succeed. Both the decision engine and the grab itself have to agree on
        // that or one of them will block a grab the other lets through, so the test lives here.
        [JsonIgnore]
        public virtual bool IsMagnetOnly => false;

        // Identity for de-duping search results. The indexer-supplied Guid alone is not enough:
        // RssParser only mints one when the <guid> element is absent, so a blank element, or a
        // tracker that derives the guid from the title, hands every same-title release the same
        // Guid - and a DistinctBy on that silently drops the clean siblings of an unparseable
        // release, leaving the user one row that says "Unable to parse release". Title and Size
        // separate those; a genuine duplicate of the same release is equal in all three.
        // DownloadUrl is deliberately excluded, since some indexers mint a per-request token.
        [JsonIgnore]
        public string DedupeKey => $"{Guid}_{Title}_{Size}";

        [JsonIgnore]
        public int Age => DateTime.UtcNow.Subtract(PublishDate).Days;

        [JsonIgnore]
        public double AgeHours => DateTime.UtcNow.Subtract(PublishDate).TotalHours;

        [JsonIgnore]
        public double AgeMinutes => DateTime.UtcNow.Subtract(PublishDate).TotalMinutes;

        public override string ToString()
        {
            return string.Format("[{0}] {1} [{2}]", PublishDate, Title, Size);
        }

        public virtual string ToString(string format)
        {
            switch (format.ToUpperInvariant())
            {
                case "L": // Long format
                    var stringBuilder = new StringBuilder();
                    stringBuilder.AppendLine("Guid: " + Guid ?? "Empty");
                    stringBuilder.AppendLine("Title: " + Title ?? "Empty");
                    stringBuilder.AppendLine("Size: " + Size ?? "Empty");
                    stringBuilder.AppendLine("InfoUrl: " + InfoUrl ?? "Empty");
                    stringBuilder.AppendLine("DownloadUrl: " + DownloadUrl ?? "Empty");
                    stringBuilder.AppendLine("Indexer: " + Indexer ?? "Empty");
                    stringBuilder.AppendLine("CommentUrl: " + CommentUrl ?? "Empty");
                    stringBuilder.AppendLine("DownloadProtocol: " + DownloadProtocol ?? "Empty");
                    stringBuilder.AppendLine("SteamAppId: " + SteamAppId ?? "Empty");
                    stringBuilder.AppendLine("IgdbId: " + IgdbId ?? "Empty");
                    stringBuilder.AppendLine("PublishDate: " + PublishDate ?? "Empty");
                    return stringBuilder.ToString();
                default:
                    return ToString();
            }
        }
    }
}
