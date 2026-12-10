using System;
using System.Linq;
using NLog;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Games;
using NzbDrone.Core.History;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class AlreadyImportedSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly IHistoryService _historyService;
        private readonly IConfigService _configService;
        private readonly IMediaFileService _mediaFileService;
        private readonly Logger _logger;

        public AlreadyImportedSpecification(IHistoryService historyService,
                                            IConfigService configService,
                                            IMediaFileService mediaFileService,
                                            Logger logger)
        {
            _historyService = historyService;
            _configService = configService;
            _mediaFileService = mediaFileService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Database;
        public RejectionType Type => RejectionType.Permanent;

        public DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            var cdhEnabled = _configService.EnableCompletedDownloadHandling;

            if (!cdhEnabled)
            {
                _logger.Debug("Skipping already imported check because CDH is disabled");
                return DownloadSpecDecision.Accept();
            }

            var game = subject.Game;

            _logger.Debug("Performing already imported check on report");
            if (game != null)
            {
                if (!game.HasFile)
                {
                    _logger.Debug("Skipping already imported check for game without file");
                    return DownloadSpecDecision.Accept();
                }

                var historyForGame = _historyService.GetByGameId(game.Id, null);
                var lastGrabbed = historyForGame.FirstOrDefault(h => h.EventType == GameHistoryEventType.Grabbed);

                if (lastGrabbed == null)
                {
                    return DownloadSpecDecision.Accept();
                }

                var imported = historyForGame.FirstOrDefault(h =>
                    h.EventType == GameHistoryEventType.DownloadFolderImported &&
                    h.DownloadId == lastGrabbed.DownloadId);

                if (imported == null)
                {
                    return DownloadSpecDecision.Accept();
                }

                var release = subject.Release;

                // A release we grabbed and imported is the file on disk, so offering it again
                // can never be an upgrade over that file. This used to stand down when the
                // grabbed and imported qualities matched, on the theory that the upgrade
                // comparison would then reject it - but that comparison is only as good as
                // the stored file, and it scores the file (folder name, detected language)
                // differently from the release (full indexer title). Any profile that allows
                // upgrades could rate the same release above its own import and grab it again
                // (#298), so the identity check applies whatever the qualities are.
                var sameHash = false;

                if (release.DownloadProtocol == DownloadProtocol.Torrent)
                {
                    var torrentInfo = release as TorrentInfo;

                    sameHash = torrentInfo?.InfoHash != null &&
                               string.Equals(torrentInfo.InfoHash, lastGrabbed.DownloadId, StringComparison.OrdinalIgnoreCase);
                }

                // Only based on title because a release with the same title on another indexer/released at
                // a different time very likely has the exact same content and we don't need to also try it.
                var sameTitle = release.Title.Equals(lastGrabbed.SourceTitle, StringComparison.InvariantCultureIgnoreCase);

                if ((sameHash || sameTitle) && !ImportedFileIsStillOnDisk(game, imported))
                {
                    _logger.Debug("The file imported from the last grab is no longer on disk, skipping already imported check");
                    return DownloadSpecDecision.Accept();
                }

                if (sameHash)
                {
                    _logger.Debug("Has same torrent hash as a grabbed and imported release");
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.AlreadyImportedSameHash, "Has same torrent hash as a grabbed and imported release");
                }

                if (sameTitle)
                {
                    _logger.Debug("Has same release name as a grabbed and imported release");
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.AlreadyImportedSameName, "Has same release name as a grabbed and imported release");
                }
            }

            return DownloadSpecDecision.Accept();
        }

        // The import event records the id of the file it created. When that file has since
        // been deleted or replaced (a re-download after the user removed it, an upgrade) the
        // release is no longer "already imported" and the regular upgrade checks decide. An
        // event without a usable id predates the field and counts as still present.
        private bool ImportedFileIsStillOnDisk(Game game, GameHistory imported)
        {
            if (imported.Data == null ||
                !imported.Data.TryGetValue("FileId", out var value) ||
                !int.TryParse(value, out var fileId) ||
                fileId <= 0)
            {
                return true;
            }

            var files = _mediaFileService.GetFilesByGame(game.Id);

            return files != null && files.Any(f => f.Id == fileId);
        }
    }
}
