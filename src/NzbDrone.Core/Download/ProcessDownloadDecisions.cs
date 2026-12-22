using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.Pending;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Download
{
    public interface IProcessDownloadDecisions
    {
        Task<ProcessedDecisions> ProcessDecisions(List<DownloadDecision> decisions);
        Task<GrabOutcome> ProcessDecision(DownloadDecision decision, int? downloadClientId);
    }

    public class ProcessDownloadDecisions : IProcessDownloadDecisions
    {
        private readonly IDownloadService _downloadService;
        private readonly IPrioritizeDownloadDecision _prioritizeDownloadDecision;
        private readonly IPendingReleaseService _pendingReleaseService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public ProcessDownloadDecisions(IDownloadService downloadService,
                                        IPrioritizeDownloadDecision prioritizeDownloadDecision,
                                        IPendingReleaseService pendingReleaseService,
                                        IEventAggregator eventAggregator,
                                        Logger logger)
        {
            _downloadService = downloadService;
            _prioritizeDownloadDecision = prioritizeDownloadDecision;
            _pendingReleaseService = pendingReleaseService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public async Task<ProcessedDecisions> ProcessDecisions(List<DownloadDecision> decisions)
        {
            var qualifiedReports = GetQualifiedReports(decisions);
            var prioritizedDecisions = _prioritizeDownloadDecision.PrioritizeDecisionsForGames(qualifiedReports);
            var grabbed = new List<DownloadDecision>();
            var pending = new List<DownloadDecision>();
            var rejected = decisions.Where(d => d.Rejected).ToList();

            var pendingAddQueue = new List<Tuple<DownloadDecision, PendingReleaseReason>>();

            var usenetFailed = false;
            var torrentFailed = false;

            foreach (var report in prioritizedDecisions)
            {
                var downloadProtocol = report.RemoteGame.Release.DownloadProtocol;

                // Skip if already grabbed
                if (IsGameProcessed(grabbed, report))
                {
                    continue;
                }

                if (report.TemporarilyRejected)
                {
                    PreparePending(pendingAddQueue, grabbed, pending, report, PendingReleaseReason.Delay);
                    continue;
                }

                if ((downloadProtocol == DownloadProtocol.Usenet && usenetFailed) ||
                    (downloadProtocol == DownloadProtocol.Torrent && torrentFailed))
                {
                    PreparePending(pendingAddQueue, grabbed, pending, report, PendingReleaseReason.DownloadClientUnavailable);
                    continue;
                }

                var outcome = await ProcessDecisionInternal(report);

                switch (outcome.Result)
                {
                    case ProcessedDecisionResult.Grabbed:
                        {
                            grabbed.Add(report);
                            break;
                        }

                    case ProcessedDecisionResult.Pending:
                        {
                            PreparePending(pendingAddQueue, grabbed, pending, report, PendingReleaseReason.Delay);
                            break;
                        }

                    case ProcessedDecisionResult.Rejected:
                        {
                            rejected.Add(report);
                            break;
                        }

                    case ProcessedDecisionResult.Failed:
                        {
                            PreparePending(pendingAddQueue, grabbed, pending, report, PendingReleaseReason.DownloadClientUnavailable);

                            if (downloadProtocol == DownloadProtocol.Usenet)
                            {
                                usenetFailed = true;
                            }
                            else if (downloadProtocol == DownloadProtocol.Torrent)
                            {
                                torrentFailed = true;
                            }

                            break;
                        }

                    case ProcessedDecisionResult.Skipped:
                        {
                            break;
                        }
                }
            }

            if (pendingAddQueue.Any())
            {
                _pendingReleaseService.AddMany(pendingAddQueue);
            }

            return new ProcessedDecisions(grabbed, pending, rejected);
        }

        public async Task<GrabOutcome> ProcessDecision(DownloadDecision decision, int? downloadClientId)
        {
            if (decision == null)
            {
                return new GrabOutcome(ProcessedDecisionResult.Skipped);
            }

            if (!IsQualifiedReport(decision))
            {
                return new GrabOutcome(ProcessedDecisionResult.Rejected);
            }

            if (decision.TemporarilyRejected)
            {
                _pendingReleaseService.Add(decision, PendingReleaseReason.Delay);

                return new GrabOutcome(ProcessedDecisionResult.Pending);
            }

            var outcome = await ProcessDecisionInternal(decision, downloadClientId);

            if (outcome.Result == ProcessedDecisionResult.Failed)
            {
                _pendingReleaseService.Add(decision, PendingReleaseReason.DownloadClientUnavailable);
            }

            return outcome;
        }

        internal List<DownloadDecision> GetQualifiedReports(IEnumerable<DownloadDecision> decisions)
        {
            return decisions.Where(IsQualifiedReport).ToList();
        }

        internal bool IsQualifiedReport(DownloadDecision decision)
        {
            // Process both approved and temporarily rejected
            return (decision.Approved || decision.TemporarilyRejected) && decision.RemoteGame.Game != null;
        }

        private bool IsGameProcessed(List<DownloadDecision> decisions, DownloadDecision report)
        {
            var gameId = report.RemoteGame.Game.Id;

            return decisions.Select(r => r.RemoteGame.Game)
                            .Select(e => e.Id)
                            .ToList()
                            .Contains(gameId);
        }

        private void PreparePending(List<Tuple<DownloadDecision, PendingReleaseReason>> queue, List<DownloadDecision> grabbed, List<DownloadDecision> pending, DownloadDecision report, PendingReleaseReason reason)
        {
            // If a release was already grabbed with a matching game we should store it as a fallback
            // and filter it out the next time it is processed.
            // If a higher quality release failed to add to the download client, but a lower quality release
            // was sent to another client we still list it normally so it apparent that it'll grab next time.
            // Delayed is treated the same, but only the first is listed the subsequent items as stored as Fallback.
            if (IsGameProcessed(grabbed, report) ||
                IsGameProcessed(pending, report))
            {
                reason = PendingReleaseReason.Fallback;
            }

            queue.Add(Tuple.Create(report, reason));
            pending.Add(report);
        }

        private async Task<GrabOutcome> ProcessDecisionInternal(DownloadDecision decision, int? downloadClientId = null)
        {
            var remoteGame = decision.RemoteGame;
            var remoteIndexer = remoteGame.Release.Indexer;

            try
            {
                _logger.Trace("Grabbing release '{0}' from Indexer {1} at priority {2}.", remoteGame, remoteIndexer, remoteGame.Release.IndexerPriority);
                await _downloadService.DownloadReport(remoteGame, downloadClientId);

                return new GrabOutcome(ProcessedDecisionResult.Grabbed);
            }
            catch (IndexerBlockedException ex)
            {
                // Nothing was sent, so this is not a grab failure: recording one would spam
                // history with a row per release per cycle for as long as the indexer is down,
                // and would count towards the repeated-failure cap in FailedGrabService, which
                // would blocklist releases for their indexer's outage. DownloadService already
                // logged the skip at Warn with the indexer and the expiry.
                return new GrabOutcome(ProcessedDecisionResult.Skipped, ex.Message);
            }
            catch (ReleaseUnavailableException ex)
            {
                _logger.Warn("Failed to download release '{0}' from Indexer {1}. Release not available", remoteGame, remoteIndexer);
                _eventAggregator.PublishEvent(new GameGrabFailedEvent(remoteGame, ex.Message));

                return new GrabOutcome(ProcessedDecisionResult.Rejected, ex.Message);
            }
            catch (Exception ex)
            {
                if (ex is DownloadClientUnavailableException || ex is DownloadClientAuthenticationException)
                {
                    // Deliberately not a grab failure: this one is stored and retried, so a
                    // history row saying the grab failed would be wrong as often as it is right.
                    _logger.Debug(ex, "Failed to send release '{0}' from Indexer {1} to download client, storing until later.", remoteGame, remoteIndexer);

                    return new GrabOutcome(ProcessedDecisionResult.Failed, ex.Message);
                }
                else
                {
                    _logger.Warn(ex, "Couldn't add release '{0}' from Indexer {1} to download queue.", remoteGame, remoteIndexer);
                    _eventAggregator.PublishEvent(new GameGrabFailedEvent(remoteGame, ex.Message));

                    return new GrabOutcome(ProcessedDecisionResult.Skipped, ex.Message);
                }
            }
        }
    }
}
