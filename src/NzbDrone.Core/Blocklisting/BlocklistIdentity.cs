using System;
using System.Collections.Generic;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Blocklisting
{
    // Which releases a blocklist row stands for, and which torrent hash a failed
    // download is recorded under so that it can be recognised again.
    internal static class BlocklistIdentity
    {
        // Knowingly left as upstream has it, divergence considered and declined: the bare
        // PublishedDate equality below returns true while ignoring indexer and size, and
        // the indexer test in the second branch is negated, which makes a blank stored
        // indexer an *under*-block here -- the mirror image of the torrent path. Both are
        // inherited from upstream, usenet is not the path that over-blocks pushed
        // releases, and changing them would silently un-blocklist existing usenet rows.
        public static bool SameNzb(Blocklist item, ReleaseInfo release)
        {
            if (item.PublishedDate == release.PublishDate)
            {
                return true;
            }

            if (!HasSameIndexer(item, release.Indexer) &&
                HasSamePublishedDate(item, release.PublishDate) &&
                HasSameSize(item, release.Size))
            {
                return true;
            }

            return false;
        }

        public static bool SameTorrent(Blocklist item, TorrentInfo release)
        {
            // Two known, different hashes are two different torrents, whatever the title
            // says. This is the half that stops a blocklisted release from blocking every
            // later release of the same game from the same indexer.
            if (release.InfoHash.IsNotNullOrWhiteSpace() && item.TorrentInfoHash.IsNotNullOrWhiteSpace())
            {
                return release.InfoHash.Equals(item.TorrentInfoHash, StringComparison.InvariantCultureIgnoreCase);
            }

            // Either side's hash is unknown, so title, indexer and size are all we have.
            // A pushed release essentially never has a hash at this point: nothing parses
            // a magnet at push time and the infohash is only learned in TorrentClientBase
            // at grab time, which is strictly after this spec runs. Title + indexer alone
            // therefore used to reject every re-release of an already-blocklisted title
            // from the same indexer, however different the actual torrent was.
            //
            // So when both sides report a usable size, the size must agree too. When
            // either side's size is unknown the old indexer-only behaviour stands, which
            // keeps legacy and sizeless rows blocking exactly what they block today.
            if (HasSameIndexer(item, release.Indexer))
            {
                return !HasKnownSize(item) || !IsKnownSize(release.Size) || HasSameSize(item, release.Size);
            }

            // No hash to compare and a different indexer label. The source title already
            // matched exactly for this same game, so an equal size means this is the same
            // release re-offered under a second indexer name -- which is how one bad
            // torrent kept getting re-grabbed after being blocklisted. A genuinely
            // different torrent of the same title differs in size, and a row with no
            // recorded size stays indexer-scoped rather than becoming a wildcard.
            return HasKnownSize(item) && HasSameSize(item, release.Size);
        }

        public static string FailedTorrentHash(DownloadFailedEvent message)
        {
            var protocol = (DownloadProtocol)Convert.ToInt32(message.Data.GetValueOrDefault("protocol"));

            if (message.TrackedDownload?.Protocol == DownloadProtocol.Torrent)
            {
                return message.TrackedDownload.DownloadItem.DownloadId;
            }

            var hash = message.Data.GetValueOrDefault("torrentInfoHash", null);

            if (hash.IsNotNullOrWhiteSpace())
            {
                return hash;
            }

            // Every other path that can reach here is a failure without a TrackedDownload
            // (manual "mark as failed" on a history row, most notably), and the grab only
            // recorded a torrentInfoHash when the indexer supplied one up front -- pushes
            // and most Torznab results don't. For a torrent the download client's id is
            // the infohash, which is exactly what the TrackedDownload branch above stores,
            // so use it rather than writing a torrent row that can never be hash-matched.
            if (protocol == DownloadProtocol.Torrent && message.DownloadId.IsNotNullOrWhiteSpace())
            {
                return message.DownloadId;
            }

            return null;
        }

        private static bool HasSameIndexer(Blocklist item, string indexer)
        {
            // A blank stored indexer stays a wildcard, deliberately. Rows reach that state
            // legitimately (manual blocklists, and indexers that report no name), and
            // treating blank as "matches nothing" would make those rows dead weight that
            // never blocks anything. It is only reached when at least one side has no
            // infohash, and now that the caller also demands size agreement whenever both
            // sizes are known, a blank-indexer row only blocks a release of the same title
            // and the same size for the same game -- which is a sound identity, so the
            // wildcard is no longer an over-block and does not need removing.
            if (item.Indexer.IsNullOrWhiteSpace())
            {
                return true;
            }

            return item.Indexer.Equals(indexer, StringComparison.InvariantCultureIgnoreCase);
        }

        private static bool HasSamePublishedDate(Blocklist item, DateTime publishedDate)
        {
            if (!item.PublishedDate.HasValue)
            {
                return true;
            }

            return item.PublishedDate.Value.AddMinutes(-2) <= publishedDate &&
                   item.PublishedDate.Value.AddMinutes(2) >= publishedDate;
        }

        // A size is only evidence when it is actually populated. The column is nullable,
        // and the realistic bad state is 0 rather than null: anything that writes a row
        // from a history payload with no recorded size parses it as 0. Treating 0 as a
        // real size would make every sizeless row match only other sizeless rows.
        private static bool HasKnownSize(Blocklist item)
        {
            return IsKnownSize(item.Size);
        }

        private static bool IsKnownSize(long? size)
        {
            return size.HasValue && size.Value > 0;
        }

        private static bool HasSameSize(Blocklist item, long size)
        {
            if (!item.Size.HasValue)
            {
                return true;
            }

            var difference = Math.Abs(item.Size.Value - size);

            return difference <= 2.Megabytes();
        }
    }
}
