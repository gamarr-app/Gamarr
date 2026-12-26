using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles
{
    // Retention for update components (#149): when a new update imports, keep
    // the newest N updates (default 3) plus, optionally, the newest of
    // each major version; older ones go to the recycle bin along with their
    // records and component slots. An update is the Updates/<version> unit,
    // whether it is one folder record or several file records. UpdateRetentionCount of 0 keeps everything.
    public class UpdateRetentionService : IHandle<GameFileAddedEvent>
    {
        private readonly IMediaFileService _mediaFileService;
        private readonly IGameComponentRepository _componentRepository;
        private readonly IGameService _gameService;
        private readonly IConfigService _configService;
        private readonly IRecycleBinProvider _recycleBinProvider;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public UpdateRetentionService(IMediaFileService mediaFileService,
                                      IGameComponentRepository componentRepository,
                                      IGameService gameService,
                                      IConfigService configService,
                                      IRecycleBinProvider recycleBinProvider,
                                      IDiskProvider diskProvider,
                                      Logger logger)
        {
            _mediaFileService = mediaFileService;
            _componentRepository = componentRepository;
            _gameService = gameService;
            _configService = configService;
            _recycleBinProvider = recycleBinProvider;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        private static bool IsUpdateUnit(GameFile file)
        {
            // Pruning deletes, so it stays inside the folder exactly as the import
            // writes it. An "updates" folder the user made is left alone.
            return GameFileUnit.IsUpdate(file) && file.RelativePath.StartsWith(GameFileUnit.UpdatesFolder, StringComparison.Ordinal);
        }

        // The update a record belongs to: the first segment under Updates/. That is
        // the version folder for Updates/<version> and Updates/<version>/<name>.nsp,
        // and the file name itself for a file sitting directly in Updates/, which is
        // therefore an update of its own.
        private static string UnitName(GameFile file)
        {
            var name = GameFileUnit.GetUnitName(file.RelativePath, GameFileUnit.UpdatesFolder);

            return name.IsNullOrWhiteSpace() ? file.RelativePath : name;
        }

        public void Handle(GameFileAddedEvent message)
        {
            if (!IsUpdateUnit(message.GameFile))
            {
                return;
            }

            var retention = _configService.UpdateRetentionCount;

            if (retention <= 0)
            {
                return;
            }

            var game = message.GameFile.Game ?? _gameService.FindGame(message.GameFile.GameId);

            if (game == null)
            {
                return;
            }

            // Retention counts update units, not records. Where each file is tracked
            // (consoles) one update is several records under Updates/<version>/, and
            // counting them as separate updates would recycle half of a kept update.
            var updates = _mediaFileService.GetFilesByGame(game.Id)
                                           .Where(IsUpdateUnit)
                                           .GroupBy(UnitName)
                                           .Select(g => new UpdateUnit(g.Key, g.ToList()))
                                           .OrderByDescending(u => u.Version)
                                           .ToList();

            if (updates.Count <= retention)
            {
                return;
            }

            // The update that was just imported is never pruned, even when it is
            // unversioned (sorts last) or older than the rest, so the import that
            // triggered this can't delete its own files. That can keep one more than
            // the count until the next import.
            var keep = updates.Take(retention).Select(u => u.Name).ToHashSet();
            keep.Add(UnitName(message.GameFile));

            if (_configService.UpdateRetentionKeepOnePerMajor)
            {
                // Unversioned units have no major, so they only survive by being
                // among the newest or by being the one just added.
                foreach (var majorGroup in updates.Where(u => u.Version.HasValue)
                                                  .GroupBy(u => u.Version.Major))
                {
                    // List is sorted newest-first, so First() is the newest
                    // update of this major version.
                    keep.Add(majorGroup.First().Name);
                }
            }

            foreach (var stale in updates.Where(u => !keep.Contains(u.Name)).ToList())
            {
                var recycledAll = true;

                foreach (var file in stale.Files)
                {
                    var path = Path.Combine(game.Path, file.RelativePath);

                    try
                    {
                        // An update is a folder (Updates/<version>) on a PC game and files
                        // (Updates/<version>/<name>.nsp) where each file is tracked, so recycle
                        // whichever the record points at, or the row goes and the file stays to
                        // be adopted again by the next scan.
                        GameFileRecycler.Recycle(_diskProvider, _recycleBinProvider, _diskProvider.GetParentFolder(game.Path), path, out _);
                    }
                    catch (Exception e)
                    {
                        // Keep the DB row so the file is retried later, and don't abort the
                        // remaining files and updates. This runs on the event aggregator thread
                        // with no caller to report to.
                        _logger.Error(e, "Unable to delete stale update: '{0}'", path);
                        recycledAll = false;
                        continue;
                    }

                    _mediaFileService.Delete(file, DeleteMediaFileReason.Upgrade);

                    if (file.ComponentId > 0)
                    {
                        _componentRepository.Delete(file.ComponentId);
                    }
                }

                if (recycledAll)
                {
                    _logger.Info("Update retention: removed {0} from {1} (keeping {2} newest)", stale.Name, game.Title, retention);
                }
            }
        }

        private class UpdateUnit
        {
            public UpdateUnit(string name, List<GameFile> files)
            {
                Name = name;
                Files = files;

                // Files of one update normally agree. When they don't, the unit is
                // as new as its newest file; when none has a version it is
                // unversioned and ranks oldest.
                Version = files.Where(f => f.GameVersion?.HasValue == true)
                               .Select(f => f.GameVersion)
                               .DefaultIfEmpty(new GameVersion())
                               .Max();
            }

            public string Name { get; }
            public List<GameFile> Files { get; }
            public GameVersion Version { get; }
        }
    }
}
