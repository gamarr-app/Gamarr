using System;
using System.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Download
{
    /// <summary>
    /// How grabbing treats an indexer that is backed off, and how long a rate
    /// limit on a grab backs one off.
    /// </summary>
    internal static class IndexerGrabBackOff
    {
        // What a 429 with no Retry-After header is worth. HttpIndexerBase has always used an
        // hour for exactly this case on the search side; the grab side passing TimeSpan.Zero
        // through instead is why a grab-side rate limit never accumulated any back-off.
        private static readonly TimeSpan MinimumIndexerBackOff = TimeSpan.FromHours(1);

        // A 429 is the indexer saying "stop asking", whether or not it bothered to
        // attach a Retry-After. Prowlarr's grab-limit 429 carries none, so this used
        // to record a plain escalating failure - and the very next successful search
        // against the same indexer cleared it again through RecordSuccess. The
        // back-off could therefore never survive a single RSS cycle.
        public static TimeSpan RetryAfter(TooManyRequestsException exception)
        {
            return exception.RetryAfter != TimeSpan.Zero ? exception.RetryAfter : MinimumIndexerBackOff;
        }

        // Grabbing normally means fetching the .torrent/.nzb back from the indexer, so an indexer
        // that is already backed off after recent failures cannot serve one. Attempting it anyway
        // does not merely fail: the indexer re-arms its own rate limit from the attempt, so the
        // block never expires and every search in the instance keeps losing that indexer -
        // including searches for unrelated games. The search side has always filtered these out
        // (IndexerFactory.FilterBlockedIndexers); every grab entry point funnels through here, so
        // this is the one place that gives all of them the same treatment. In particular it also
        // covers the second and later releases of a single batch, whose decisions were made
        // before the first grab in that batch armed the block. Magnet-only and pushed releases
        // are exempt, as they are from BlockedIndexerSpecification (RemoteGame.IgnoresIndexerStatus).
        public static void EnsureNotBlocked(IIndexerStatusService indexerStatusService, RemoteGame remoteGame, Logger logger)
        {
            var indexerId = remoteGame.Release.IndexerId;

            if (indexerId <= 0 || remoteGame.IgnoresIndexerStatus)
            {
                return;
            }

            var blockedIndexer = indexerStatusService.GetBlockedProviders().FirstOrDefault(v => v.ProviderId == indexerId);

            if (blockedIndexer == null)
            {
                return;
            }

            var disabledTill = blockedIndexer.DisabledTill.Value.ToLocalTime();

            logger.Warn("Not grabbing '{0}': indexer {1} is blocked till {2} due to recent failures.", remoteGame.Release.Title, remoteGame.Release.Indexer, disabledTill);

            throw new IndexerBlockedException(remoteGame.Release, $"Indexer {remoteGame.Release.Indexer} is blocked till {disabledTill} due to recent failures, not grabbing release");
        }
    }
}
