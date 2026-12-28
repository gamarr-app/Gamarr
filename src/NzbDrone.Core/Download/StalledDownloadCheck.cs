using System;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.History;

namespace NzbDrone.Core.Download
{
    /// <summary>
    /// Fails a download Gamarr grabbed that has made no progress for longer
    /// than its client allows.
    /// </summary>
    public interface IStalledDownloadCheck
    {
        void Check(TrackedDownload trackedDownload);
    }

    public class StalledDownloadCheck : IStalledDownloadCheck
    {
        private readonly IHistoryService _historyService;
        private readonly IDownloadClientFactory _downloadClientFactory;
        private readonly Logger _logger;

        public StalledDownloadCheck(IHistoryService historyService,
                                    IDownloadClientFactory downloadClientFactory,
                                    Logger logger)
        {
            _historyService = historyService;
            _downloadClientFactory = downloadClientFactory;
            _logger = logger;
        }

        public void Check(TrackedDownload trackedDownload)
        {
            // Paused and queued downloads aren't expected to make progress, so
            // they can't stall. Actual stalled torrents surface as Downloading
            // or Warning (e.g. qBittorrent's stalledDL) and stay eligible.
            if (trackedDownload.DownloadItem.RemainingSize <= 0 ||
                trackedDownload.DownloadItem.Status is DownloadItemStatus.Completed
                    or DownloadItemStatus.Paused
                    or DownloadItemStatus.Queued)
            {
                return;
            }

            var clientDef = _downloadClientFactory.Find(trackedDownload.DownloadClient);
            var timeoutHours = clientDef?.StallTimeoutHours ?? 0;

            if (timeoutHours <= 0 || trackedDownload.RemainingSizeChangedAt is not { } lastProgressAt)
            {
                return;
            }

            var stalledFor = DateTime.UtcNow - lastProgressAt;
            if (stalledFor < TimeSpan.FromHours(timeoutHours))
            {
                return;
            }

            var grabbedItems = _historyService.Find(trackedDownload.DownloadItem.DownloadId, GameHistoryEventType.Grabbed);
            if (grabbedItems.Empty())
            {
                // No grab history — warn but don't fail (we can't blocklist or re-search what we didn't grab).
                trackedDownload.Warn("Download has been stalled for {0:N1} hours, but wasn't grabbed by Gamarr", stalledFor.TotalHours);
                return;
            }

            _logger.Info("Download '{0}' stalled for {1:N1} hours ({2} bytes remaining unchanged); marking as failed", CleanseLogMessage.SanitizeLogParam(trackedDownload.DownloadItem.Title), stalledFor.TotalHours, trackedDownload.LastRemainingSize);

            // Fail() (not a bare state change) also sets CanBeRemoved, without
            // which DownloadEventHub skips RemoveFailedDownloads and the dead
            // torrent stays in the client forever, holding its partial data.
            trackedDownload.Fail();
        }
    }
}
