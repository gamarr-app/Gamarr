using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.RomCatalog
{
    public interface IGameFileHashService
    {
        List<GameFileHash> GetCurrentHashes(List<GameFile> gameFiles);
        GameFileHash GetHash(int gameFileId, string path, RomPayload payload, GameFileHash stored);
        void QueueHashing(int gameId);
        void HashGameFiles(int gameId);
    }

    /// <summary>
    /// Computes and stores the No-Intro hash triplet of the ROM a game file
    /// holds. Hashing only ever happens here: for component-linked files on
    /// import, on rescan, or when something (the components endpoint) notices a
    /// file it has no hashes for, and for any file a ROM check asks about.
    /// Request paths get whatever is already stored (#205).
    /// </summary>
    public class GameFileHashService : IGameFileHashService,
                                       IExecute<GameFileHashCommand>,
                                       IHandle<GameFileAddedEvent>,
                                       IHandle<GameScannedEvent>,
                                       IHandle<GameFileDeletedEvent>
    {
        private readonly IGameFileHashRepository _repository;
        private readonly IMediaFileService _mediaFileService;
        private readonly IGameService _gameService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;
        private readonly object _storeLock = new ();

        public GameFileHashService(IGameFileHashRepository repository,
                                   IMediaFileService mediaFileService,
                                   IGameService gameService,
                                   IManageCommandQueue commandQueueManager,
                                   IDiskProvider diskProvider,
                                   Logger logger)
        {
            _repository = repository;
            _mediaFileService = mediaFileService;
            _gameService = gameService;
            _commandQueueManager = commandQueueManager;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        /// <summary>
        /// The stored triplets that still describe the given files. Database only
        /// — no disk access, so this is safe on a request path. The size recorded
        /// at hashing time is compared against the size the scan last saw; the
        /// last-write half of the key is checked by the hashing command itself,
        /// which runs on every rescan.
        /// </summary>
        public List<GameFileHash> GetCurrentHashes(List<GameFile> gameFiles)
        {
            var fileById = gameFiles.ToDictionary(x => x.Id);

            try
            {
                return _repository.GetByGameFileIds(fileById.Keys.ToList())
                    .Where(hash => fileById[hash.GameFileId].Size == hash.Size)
                    .ToList();
            }
            catch (DbException ex)
            {
                // Same exposure as PlatformRootFolders (Sentry
                // DOTNET-ASPNETCORE-36): GameFileHashes was added by a
                // migration whose version an install can have recorded
                // without the table existing, and this is read by the
                // components GET. "No hashes yet" is an ordinary state here —
                // the hashing command fills them in — so degrade to it rather
                // than 500 the components panel.
                _logger.Error(ex, "Unable to read stored game file hashes; treating them as not yet computed. Restart Gamarr to let the repair migration recreate the table.");

                return new List<GameFileHash>();
            }
        }

        public void QueueHashing(int gameId)
        {
            if (gameId <= 0)
            {
                return;
            }

            // The queue collapses an identical command that is still pending, so
            // a burst of panel loads for the same game queues one hash pass.
            _commandQueueManager.Push(new GameFileHashCommand(gameId));
        }

        public void HashGameFiles(int gameId)
        {
            var game = _gameService.FindGame(gameId);

            if (game == null)
            {
                return;
            }

            var files = _mediaFileService.GetFilesByGame(gameId).Where(x => x.ComponentId > 0).ToList();
            var storedByFileId = _repository.GetByGameFileIds(files.Select(x => x.Id).ToList())
                .GroupBy(x => x.GameFileId)
                .ToDictionary(x => x.Key, x => x.First());

            foreach (var file in files)
            {
                storedByFileId.TryGetValue(file.Id, out var stored);
                HashGameFile(file, game, stored);
            }
        }

        /// <summary>
        /// The triplet of the ROM in the file, taken from the stored one while
        /// the file's size and last-write time are unchanged, so the file is
        /// read once. Throws when it cannot be read.
        /// </summary>
        public GameFileHash GetHash(int gameFileId, string path, RomPayload payload, GameFileHash stored)
        {
            var size = _diskProvider.GetFileSize(path);
            var lastModified = _diskProvider.FileGetLastWrite(path);

            if (stored != null && stored.Matches(size, lastModified))
            {
                return stored;
            }

            var hash = Store(gameFileId, size, lastModified, payload.ComputeHashes());
            _logger.Debug("Hashed game file {0} for No-Intro catalog matching", path);

            return hash;
        }

        public void Execute(GameFileHashCommand message)
        {
            HashGameFiles(message.GameId);
        }

        public void Handle(GameFileAddedEvent message)
        {
            QueueHashing(message.GameFile.GameId);
        }

        public void Handle(GameScannedEvent message)
        {
            QueueHashing(message.Game.Id);
        }

        public void Handle(GameFileDeletedEvent message)
        {
            _repository.DeleteByGameFileIds(new List<int> { message.GameFile.Id });
        }

        private void HashGameFile(GameFile file, Game game, GameFileHash stored)
        {
            var path = file.GetPath(game);

            try
            {
                // A folder release has no single file to hash; No-Intro matching
                // doesn't apply to it either.
                if (!_diskProvider.FileExists(path))
                {
                    return;
                }

                using var payload = RomPayload.Open(_diskProvider, path);
                GetHash(file.Id, path, payload, stored);
            }
            catch (RomPayloadException ex)
            {
                // A zip with several files is an ordinary thing to have.
                _logger.Debug(ex, "No ROM to hash in game file {0}", path);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed hashing game file {0} for No-Intro catalog matching", path);
            }
        }

        private GameFileHash Store(int gameFileId, long size, DateTime lastModified, NoIntroHashTriplet hashes)
        {
            // A ROM check and a hash pass can reach the same file at once.
            lock (_storeLock)
            {
                var hash = _repository.GetByGameFileIds(new List<int> { gameFileId }).FirstOrDefault()
                    ?? new GameFileHash { GameFileId = gameFileId };

                hash.Size = size;
                hash.LastModifiedUtcTicks = GameFileHash.ToUtcTicks(lastModified);
                hash.Md5 = hashes.Md5;
                hash.Sha1 = hashes.Sha1;
                hash.Crc32 = hashes.Crc32;
                hash.HashedAt = DateTime.UtcNow;

                return hash.Id == 0 ? _repository.Insert(hash) : _repository.Update(hash);
            }
        }
    }
}
