using System;

namespace NzbDrone.Core.Download.TrackedDownloads
{
    /// <summary>
    /// When a tracked download last made progress, which is what the stall
    /// check measures from.
    /// </summary>
    internal static class DownloadStallClock
    {
        // A download tracked anew keeps the clock of the item it replaces.
        public static void CarryOver(TrackedDownload trackedDownload, TrackedDownload existingItem, DownloadClientItem downloadItem)
        {
            trackedDownload.LastRemainingSize = existingItem?.LastRemainingSize ?? downloadItem.RemainingSize;
            trackedDownload.RemainingSizeChangedAt = existingItem?.RemainingSizeChangedAt ?? DateTime.UtcNow;

            Update(trackedDownload, downloadItem);
        }

        public static void Update(TrackedDownload trackedDownload, DownloadClientItem downloadItem)
        {
            // Paused/queued items legitimately make no progress; keep advancing
            // the clock so the first refresh after they resume doesn't see
            // hours of "stall" and blocklist a healthy download.
            if (trackedDownload.LastRemainingSize != downloadItem.RemainingSize ||
                downloadItem.Status is DownloadItemStatus.Paused or DownloadItemStatus.Queued)
            {
                trackedDownload.LastRemainingSize = downloadItem.RemainingSize;
                trackedDownload.RemainingSizeChangedAt = DateTime.UtcNow;
            }
        }
    }
}
