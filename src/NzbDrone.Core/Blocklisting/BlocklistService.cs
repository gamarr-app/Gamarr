using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Download;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games.Events;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Blocklisting
{
    public interface IBlocklistService
    {
        bool Blocklisted(int gameId, ReleaseInfo release);
        bool BlocklistedTorrentHash(int gameId, string hash);
        PagingSpec<Blocklist> Paged(PagingSpec<Blocklist> pagingSpec);
        List<Blocklist> GetByGameId(int gameId);
        void Block(RemoteGame remoteGame, string message);
        void Delete(int id);
        void Delete(List<int> ids);
    }

    public class BlocklistService : IBlocklistService,

                                    IExecute<ClearBlocklistCommand>,
                                    IHandle<DownloadFailedEvent>,
                                    IHandleAsync<GamesDeletedEvent>
    {
        private readonly IBlocklistRepository _blocklistRepository;

        public BlocklistService(IBlocklistRepository blocklistRepository)
        {
            _blocklistRepository = blocklistRepository;
        }

        public bool Blocklisted(int gameId, ReleaseInfo release)
        {
            if (release.DownloadProtocol == DownloadProtocol.Torrent)
            {
                if (release is not TorrentInfo torrentInfo)
                {
                    return false;
                }

                if (torrentInfo.InfoHash.IsNotNullOrWhiteSpace())
                {
                    var blocklistedByTorrentInfohash = _blocklistRepository.BlocklistedByTorrentInfoHash(gameId, torrentInfo.InfoHash);

                    // A hash hit is authoritative and deliberately ignores the title and the
                    // indexer: the same torrent re-offered under a second indexer label (the
                    // same infohash arriving as "1337x" after it was blocklisted as
                    // "BigFANGroup") is the same bad download and must stay blocked.
                    if (blocklistedByTorrentInfohash.Any(b => SameTorrent(b, torrentInfo)))
                    {
                        return true;
                    }
                }

                // Fall through on a miss rather than returning false. Rows with no stored
                // hash — pending releases blocklisted before a .torrent was ever fetched,
                // and everything written before the hash was recorded — are invisible to
                // the hash query, so returning early there would silently un-blocklist
                // them the moment an incoming release happened to carry a hash.
                return _blocklistRepository.BlocklistedByTitle(gameId, release.Title)
                    .Where(b => b.Protocol == DownloadProtocol.Torrent)
                    .Any(b => SameTorrent(b, torrentInfo));
            }

            return _blocklistRepository.BlocklistedByTitle(gameId, release.Title)
                .Where(b => b.Protocol == DownloadProtocol.Usenet)
                .Any(b => SameNzb(b, release));
        }

        public bool BlocklistedTorrentHash(int gameId, string hash)
        {
            return _blocklistRepository.BlocklistedByTorrentInfoHash(gameId, hash).Any(b =>
                b.TorrentInfoHash.Equals(hash, StringComparison.InvariantCultureIgnoreCase));
        }

        public PagingSpec<Blocklist> Paged(PagingSpec<Blocklist> pagingSpec)
        {
            return _blocklistRepository.GetPaged(pagingSpec);
        }

        public List<Blocklist> GetByGameId(int gameId)
        {
            return _blocklistRepository.BlocklistedByGame(gameId);
        }

        public void Block(RemoteGame remoteGame, string message)
        {
            var blocklist = new Blocklist
                            {
                                GameId = remoteGame.Game.Id,
                                SourceTitle =  remoteGame.Release.Title,
                                Quality = remoteGame.ParsedGameInfo.Quality,
                                Date = DateTime.UtcNow,
                                PublishedDate = remoteGame.Release.PublishDate,
                                Size = remoteGame.Release.Size,
                                Indexer = remoteGame.Release.Indexer,
                                Protocol = remoteGame.Release.DownloadProtocol,
                                Message = message,
                                Languages = remoteGame.ParsedGameInfo.Languages
                            };

            if (remoteGame.Release is TorrentInfo torrentRelease)
            {
                blocklist.TorrentInfoHash = torrentRelease.InfoHash;
            }

            _blocklistRepository.Insert(blocklist);
        }

        public void Delete(int id)
        {
            _blocklistRepository.Delete(id);
        }

        public void Delete(List<int> ids)
        {
            _blocklistRepository.DeleteMany(ids);
        }

        private bool SameNzb(Blocklist item, ReleaseInfo release)
        {
            return BlocklistIdentity.SameNzb(item, release);
        }

        private bool SameTorrent(Blocklist item, TorrentInfo release)
        {
            return BlocklistIdentity.SameTorrent(item, release);
        }

        public void Execute(ClearBlocklistCommand message)
        {
            _blocklistRepository.Purge();
        }

        public void Handle(DownloadFailedEvent message)
        {
            var blocklist = new Blocklist
            {
                GameId = message.GameId,
                SourceTitle = message.SourceTitle,
                Quality = message.Quality,
                Date = DateTime.UtcNow,
                PublishedDate = DateTime.Parse(message.Data.GetValueOrDefault("publishedDate")),
                Size = long.Parse(message.Data.GetValueOrDefault("size", "0")),
                Indexer = message.Data.GetValueOrDefault("indexer"),
                Protocol = (DownloadProtocol)Convert.ToInt32(message.Data.GetValueOrDefault("protocol")),
                Message = message.Message,
                Languages = message.Languages,
                TorrentInfoHash = BlocklistIdentity.FailedTorrentHash(message)
            };

            if (Enum.TryParse(message.Data.GetValueOrDefault("indexerFlags"), true, out IndexerFlags flags))
            {
                blocklist.IndexerFlags = flags;
            }

            _blocklistRepository.Insert(blocklist);
        }

        public void HandleAsync(GamesDeletedEvent message)
        {
            _blocklistRepository.DeleteForGames(message.Games.Select(m => m.Id).ToList());
        }
    }
}
