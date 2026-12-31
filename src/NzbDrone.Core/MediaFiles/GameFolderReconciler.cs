using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles
{
    public interface IGameFolderReconciler
    {
        void Reconcile(Game game, Func<List<string>> findGameFiles);
    }

    /// <summary>
    /// Brings a game's file records in line with its folder on a disk scan.
    /// Where Radarr's scan imports the video files it finds, a game folder can
    /// be one file per package (consoles), the whole folder as one file (a PC
    /// installation or a dumped game), plus update and DLC units of their own.
    /// </summary>
    public class GameFolderReconciler : IGameFolderReconciler
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IMediaFileService _mediaFileService;
        private readonly IGameService _gameService;
        private readonly IGameComponentRepository _componentRepository;
        private readonly IComponentFolderService _componentFolderService;
        private readonly Logger _logger;

        public GameFolderReconciler(IDiskProvider diskProvider,
                                    IMediaFileService mediaFileService,
                                    IGameService gameService,
                                    IGameComponentRepository componentRepository,
                                    IComponentFolderService componentFolderService,
                                    Logger logger)
        {
            _diskProvider = diskProvider;
            _mediaFileService = mediaFileService;
            _gameService = gameService;
            _componentRepository = componentRepository;
            _componentFolderService = componentFolderService;
            _logger = logger;
        }

        /// <param name="game">A game whose folder exists.</param>
        /// <param name="findGameFiles">The files in the folder that count as game
        /// files, asked for after the folder has been put into its layout.</param>
        public void Reconcile(Game game, Func<List<string>> findGameFiles)
        {
            // Check if the game folder has any content
            var filesInFolder = _diskProvider.GetFiles(game.Path, true);
            var folderHasContent = filesInFolder.Any();

            // Get existing game files from database
            var existingGameFiles = _mediaFileService.GetFilesByGame(game.Id);

            if (folderHasContent)
            {
                _componentFolderService.Organize(game, existingGameFiles);
                existingGameFiles = RemoveDuplicateRecords(game, existingGameFiles);

                // Subfolder units (update releases imported alongside the base,
                // RelativePath like Updates/<version>) are reconciled by their
                // own folder's existence and must not be absorbed or deleted by
                // the base-file logic below.
                //
                // A folder-as-file record names the game folder itself, so
                // <game folder>/<its RelativePath> is nothing on disk: without
                // the IsFolder guard it would be read as a subfolder unit that
                // had vanished, and deleted on every rescan.
                var subfolderUnits = existingGameFiles
                    .Where(f => !f.IsFolder(game) &&
                                _diskProvider.FolderExists(Path.Combine(game.Path, f.RelativePath)))
                    .ToList();

                var vanishedSubfolderUnits = existingGameFiles
                    .Where(f => !f.IsFolder(game) &&
                                !_diskProvider.FolderExists(Path.Combine(game.Path, f.RelativePath)) &&
                                !_diskProvider.FileExists(Path.Combine(game.Path, f.RelativePath)))
                    .ToList();

                foreach (var vanished in vanishedSubfolderUnits)
                {
                    _logger.Debug("Removing GameFile record for missing path: {0}", vanished.RelativePath);
                    _mediaFileService.Delete(vanished, DeleteMediaFileReason.MissingFromDisk);
                }

                existingGameFiles = existingGameFiles
                    .Except(subfolderUnits)
                    .Except(vanishedSubfolderUnits)
                    .ToList();

                var holdsFileSet = ShouldTrackPerFile(game) && HoldsFileSet(game, filesInFolder);

                if (holdsFileSet)
                {
                    existingGameFiles = CollapseIntoFolderRecord(game, existingGameFiles);
                }

                // Console titles ship as one packaged file per unit, so the
                // folder-level collapse below has to be skipped for them —
                // see ShouldTrackPerFile. Fall back to the folder record when
                // nothing on disk looks like a game file, so a console folder
                // holding only unrecognised content keeps a record at all, and
                // for a dumped game or disc set, which is one game in many files.
                var perFileCandidates = ShouldTrackPerFile(game) && !holdsFileSet
                    ? findGameFiles()
                        .Where(file => !IsUnderSubfolderUnit(subfolderUnits, game.Path.GetRelativePath(file)) &&
                                       !ConsolePackages.IsBackport(game, game.Path.GetRelativePath(file)))
                        .ToList()
                    : new List<string>();

                if (perFileCandidates.Any())
                {
                    ReconcilePerFileRecords(game, existingGameFiles, subfolderUnits, perFileCandidates);
                }
                else if (!ShouldTrackPerFile(game) || holdsFileSet || existingGameFiles.Any(f => f.IsFolder(game)) || !HoldsUnopenableGameFile(game, filesInFolder))
                {
                    // A console folder whose game file cannot be opened gets no
                    // record: the folder would pass for the game, and replacing
                    // it would remove the file with it.
                    ReconcileFolderRecord(game, existingGameFiles);
                }
            }
            else
            {
                // Folder is empty - clean up any existing GameFile records
                foreach (var existingFile in existingGameFiles)
                {
                    _logger.Debug("Removing GameFile for empty folder: {0}", existingFile.RelativePath);
                    _mediaFileService.Delete(existingFile, DeleteMediaFileReason.MissingFromDisk);
                }
            }
        }

        private void ReconcileFolderRecord(Game game, List<GameFile> existingGameFiles)
        {
            // Folder has content - treat the entire folder as a single GameFile
            var folderSize = _diskProvider.GetFolderSize(game.Path);

            // Check if we already have a folder-based GameFile
            var existingFolderFile = existingGameFiles.FirstOrDefault(f => f.IsFolder(game));

            if (existingFolderFile != null)
            {
                var dirty = false;

                // Records written before the folder name landed store an
                // empty RelativePath, and no migration rewrites them — so
                // a rescan is the only thing that can heal them. Both
                // shapes are recognised by IsFolder, which is why such a
                // row reaches here at all (and why it is excluded from the
                // vanished-subfolder sweep above).
                var folderRelativePath = game.GetFolderRelativePath();

                if (folderRelativePath.IsNotNullOrWhiteSpace() &&
                    !folderRelativePath.Equals(existingFolderFile.RelativePath, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.Debug("Normalising folder relative path for {0}: '{1}' -> '{2}'", game.Title, existingFolderFile.RelativePath, folderRelativePath);
                    existingFolderFile.RelativePath = folderRelativePath;
                    dirty = true;
                }

                if (existingFolderFile.Size != folderSize)
                {
                    _logger.Debug("Updating folder size for {0}: {1} -> {2}", game.Title, existingFolderFile.Size, folderSize);
                    existingFolderFile.Size = folderSize;
                    dirty = true;
                }

                // One write, even when both the path and the size moved.
                if (dirty)
                {
                    _mediaFileService.Update(existingFolderFile);
                }
            }
            else if (CollapseIntoFolderRecord(game, existingGameFiles).Empty())
            {
                // Records of the base game's single files (an import of one
                // file) have just become the folder record in place. With
                // none of those, it is new: update and DLC records say
                // nothing about the base game.
                _logger.Debug("Creating folder-based GameFile for {0}", game.Title);
                var folderGameFile = new GameFile
                {
                    GameId = game.Id,
                    RelativePath = game.GetFolderRelativePath(), // The folder itself is the file
                    Size = folderSize,
                    DateAdded = DateTime.UtcNow,
                    Quality = new QualityModel { Quality = Quality.Unknown },
                    Languages = new List<Language> { Language.Unknown }
                };

                _mediaFileService.Add(folderGameFile);
            }
        }

        // Granularity switch: a PC release is an *installation* — a
        // repack is dozens of .rar/.bin parts and an installed GOG game is
        // thousands of .dll/.pak files, none of which is meaningful on its
        // own — so the whole folder is tracked as one GameFile. A console
        // release is the opposite: one packaged file (.nsp/.xci/.iso/.rom) IS
        // one game, and a base sitting next to its update must stay two
        // records with two sizes rather than collapse into one row whose size
        // is the sum.
        //
        // This gates on the entry's platform rather than on sniffing
        // extensions, matching how PlatformSpecification / NoIntroCatalogDefaults
        // reason about consoles. It reuses the very same family primitives
        // GamePlatform.PlatformMatches is built from, so an entry stored as
        // plain Nintendo behaves like one stored as NintendoSwitch here
        // exactly as it already does in release filtering — PlatformMatches
        // itself is the wrong shape (it compares a wanted release platform
        // against an actual one, not "is this a console").
        // Note the codebase only ships IsNintendoFamily
        // and IsPlayStationFamily helpers — Xbox, Sega and Atari each collapse
        // to a single PlatformFamily value (MapPlatformFamily sends Xbox/360/
        // One/Series X all to PlatformFamily.Xbox), so they are named directly.
        // Unknown (the default for every pre-#150 entry) stays folder-based.
        private static bool ShouldTrackPerFile(Game game)
        {
            var platform = game.Platform;

            return GamePlatform.IsNintendoFamily(platform) ||
                   GamePlatform.IsPlayStationFamily(platform) ||
                   platform is PlatformFamily.Xbox or PlatformFamily.Sega or PlatformFamily.Atari;
        }

        // A dumped console folder (an archive extracted whole, or a release that
        // came as a folder) or a disc set in tracks. Tracked per file, its
        // eboot.bin would stand for the whole game, and replacing or deleting the
        // game would touch that one file. Only the base game's files count: what is
        // under Updates/ or DLC/ says nothing about it, tracked yet or not.
        private bool HoldsFileSet(Game game, IEnumerable<string> files)
        {
            return GamePlatform.ShipsAsFileSet(game.Platform) &&
                   GameFileSet.IsOneGame(files
                       .Where(f => !DiskScanService.IsExcludedPath(game.Path, f))
                       .Select(f => game.Path.GetRelativePath(f))
                       .Where(f => GameFileUnit.IsBase(new GameFile { RelativePath = f }) && !ConsolePackages.IsBackport(game, f)));
        }

        private bool HoldsUnopenableGameFile(Game game, IEnumerable<string> files)
        {
            return files.Any(f => MediaFileExtensions.IsGameFileExtension(Path.GetExtension(f)) &&
                                  !DiskScanService.IsExcludedPath(game.Path, f) &&
                                  _diskProvider.HasUnopenableName(f));
        }

        // Records naming single files of a game tracked as its folder (a single
        // file import, or an earlier per-file scan of a dumped game) become the
        // one folder record, and the game's primary file. The others
        // are removed from the database only: their files are parts of the game,
        // so nothing may be recycled along with them. Update, DLC and other add-on
        // records stay as they are and are not returned.
        private List<GameFile> CollapseIntoFolderRecord(Game game, List<GameFile> records)
        {
            // The caller's copy can predate a scan this one waited for.
            game.GameFileId = _gameService.FindGame(game.Id)?.GameFileId ?? game.GameFileId;

            var addOnSlots = _componentRepository.GetByGame(game.Id)
                .Where(c => !GameFileUnit.IsBaseSlot(c.ComponentType))
                .Select(c => c.Id)
                .ToHashSet();

            // The one the game points at goes first, so it is never deleted: that
            // would detach the game from it, and can unmonitor the game.
            var baseRecords = records
                .Where(f => GameFileUnit.IsBase(f) && (f.IsFolder(game) || !addOnSlots.Contains(f.ComponentId)))
                .OrderByDescending(f => f.Id == game.GameFileId)
                .ThenByDescending(f => f.IsFolder(game))
                .ToList();

            if (baseRecords.Empty())
            {
                return baseRecords;
            }

            var kept = baseRecords[0];

            foreach (var other in baseRecords.Skip(1))
            {
                _logger.Debug("Removing record of a single file of {0}: {1}", game.Title, other.RelativePath);
                _mediaFileService.Delete(other, DeleteMediaFileReason.NoLinkedEpisodes);
            }

            if (!kept.IsFolder(game))
            {
                kept.RelativePath = game.GetFolderRelativePath();
                kept.Size = _diskProvider.GetFolderSize(game.Path);
                _mediaFileService.Update(kept);
            }

            if (game.GameFileId != kept.Id)
            {
                _logger.Debug("Pointing {0} at base file record [{1}] {2}", game.Title, kept.Id, kept.RelativePath);
                game.GameFileId = kept.Id;
                _gameService.UpdateGame(game);
            }

            return new List<GameFile> { kept };
        }

        // Files inside a tracked component folder (Updates/<version>,
        // DLC/<name>) belong to that unit's record and must not get their own.
        private static bool IsUnderSubfolderUnit(List<GameFile> subfolderUnits, string relativePath)
        {
            if (relativePath.IsNullOrWhiteSpace())
            {
                return false;
            }

            var normalized = relativePath.Replace('\\', '/');

            return subfolderUnits.Any(unit => normalized.StartsWith(
                unit.RelativePath.Replace('\\', '/').TrimEnd('/') + "/",
                StringComparison.OrdinalIgnoreCase));
        }

        private static bool RelativePathMatches(string left, string right)
        {
            return left.Replace('\\', '/').Equals(right.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        // Libraries scanned before scans were serialized can hold several records
        // for one path. Keep the one the game points at, or else the oldest.
        private List<GameFile> RemoveDuplicateRecords(Game game, List<GameFile> existingGameFiles)
        {
            var kept = existingGameFiles
                .GroupBy(f => f.IsFolder(game) ? string.Empty : f.RelativePath.Replace('\\', '/'))
                .Select(g => g.OrderByDescending(f => f.Id == game.GameFileId).ThenBy(f => f.Id).First())
                .ToList();

            foreach (var duplicate in existingGameFiles.Except(kept).ToList())
            {
                _logger.Debug("Removing duplicate GameFile record [{0}] for {1}", duplicate.Id, duplicate.RelativePath);

                // Database cleanup only: the file and its extras are still in use.
                _mediaFileService.Delete(duplicate, DeleteMediaFileReason.NoLinkedEpisodes);
            }

            return kept;
        }

        // One GameFile per packaged file, reconciled against disk. Records for
        // files that have vanished were already removed by the shared
        // missing-path sweep in Reconcile; there is deliberately no blanket delete
        // of file-based records here — that is precisely what would destroy a
        // correct per-file record produced by download import.
        private void ReconcilePerFileRecords(Game game, List<GameFile> existingGameFiles, List<GameFile> subfolderUnits, List<string> filesOnDisk)
        {
            var records = existingGameFiles
                .Where(f => !IsUnderSubfolderUnit(subfolderUnits, f.RelativePath))
                .ToList();

            var folderRecords = records.Where(f => f.IsFolder(game)).ToList();
            var metadataSource = folderRecords.FirstOrDefault() ?? records.FirstOrDefault();

            // Base files before what is under Updates/ and DLC/, then largest
            // first: a console update or DLC beside the base is a fraction of its
            // size. This puts the base package first, and that ordering is
            // load-bearing — the folder record is recycled into the
            // first file and GameService assigns Game.GameFileId to the first
            // record added, so the game's primary file ends up being the base.
            var sizedFiles = new List<(string FilePath, long Size)>();

            foreach (var path in filesOnDisk)
            {
                if (_diskProvider.TryGetFileSize(path, out var size))
                {
                    sizedFiles.Add((path, size));
                }
                else
                {
                    _logger.Debug("Skipping a file of {0} that vanished during the scan: {1}", game.Title, path);
                }
            }

            // With nothing left to record, the existing records are left for the
            // next scan to judge.
            if (sizedFiles.Empty())
            {
                return;
            }

            var onDisk = sizedFiles
                .Select(f => new
                {
                    RelativePath = game.Path.GetRelativePath(f.FilePath),
                    f.Size,
                    Extension = Path.GetExtension(f.FilePath)
                })
                .OrderByDescending(f => GameFileUnit.IsBase(new GameFile { RelativePath = f.RelativePath }))
                .ThenByDescending(f => f.Size)
                .ThenBy(f => f.RelativePath, StringComparer.Ordinal)
                .ToList();

            var reconciled = new List<GameFile>();

            foreach (var file in onDisk)
            {
                var existing = records.FirstOrDefault(r => !r.IsFolder(game) &&
                                                           RelativePathMatches(r.RelativePath, file.RelativePath) &&
                                                           !reconciled.Contains(r));

                if (existing != null)
                {
                    if (existing.Size != file.Size)
                    {
                        _logger.Debug("Updating size for {0}: {1} -> {2}", existing.RelativePath, existing.Size, file.Size);
                        existing.Size = file.Size;
                        _mediaFileService.Update(existing);
                    }

                    reconciled.Add(existing);
                    continue;
                }

                var recycled = folderRecords.FirstOrDefault();

                if (recycled != null)
                {
                    // Explode a folder-level record into per-file records by
                    // repurposing the row rather than delete-then-add: the row
                    // id is what Game.GameFileId points at, and it carries the
                    // metadata of the release that produced it.
                    folderRecords.Remove(recycled);

                    _logger.Debug("Exploding folder-level GameFile for {0} into per-file record: {1}", game.Title, file.RelativePath);
                    recycled.RelativePath = file.RelativePath;
                    recycled.Size = file.Size;
                    _mediaFileService.Update(recycled);

                    reconciled.Add(recycled);
                    continue;
                }

                _logger.Debug("Adding per-file GameFile for {0}: {1}", game.Title, file.RelativePath);

                var added = _mediaFileService.Add(new GameFile
                {
                    GameId = game.Id,
                    RelativePath = file.RelativePath,
                    Size = file.Size,
                    DateAdded = metadataSource?.DateAdded ?? DateTime.UtcNow,
                    Quality = new QualityModel { Quality = MediaFileExtensions.GetQualityForExtension(file.Extension) },
                    Languages = metadataSource?.Languages ?? new List<Language> { Language.Unknown },
                    IndexerFlags = metadataSource?.IndexerFlags ?? 0,
                    ReleaseGroup = metadataSource?.ReleaseGroup,
                    GrabTitle = metadataSource?.GrabTitle
                });

                reconciled.Add(added ?? new GameFile { GameId = game.Id, RelativePath = file.RelativePath });
            }

            EnsurePrimaryFile(game, reconciled, subfolderUnits);

            // A leftover folder record can only happen if a game somehow has
            // more than one record for its content; it would otherwise sit
            // there claiming the summed size of the whole folder. Removed once
            // the game points at a file, and from the database only.
            foreach (var leftover in folderRecords)
            {
                _logger.Debug("Removing surplus folder-level GameFile record for {0}", game.Title);
                _mediaFileService.Delete(leftover, DeleteMediaFileReason.NoLinkedEpisodes);
            }

            // Backports an earlier scan recorded as game files. Removed once the
            // game points at a real one, and from the database only.
            foreach (var backport in records.Where(f => !f.IsFolder(game) && ConsolePackages.IsBackport(game, f.RelativePath)))
            {
                _logger.Debug("Removing record of a backport of {0}: {1}", game.Title, backport.RelativePath);
                _mediaFileService.Delete(backport, DeleteMediaFileReason.NoLinkedEpisodes);
            }
        }

        // With N records per game, Game.GameFileId can be left dangling when
        // the row it named is the one whose file vanished. Re-point it at the
        // base record (first reconciled = largest package) instead of leaving
        // the game looking file-less while its files are on disk. A pointer
        // that still names a tracked record is left alone.
        private void EnsurePrimaryFile(Game game, List<GameFile> reconciled, List<GameFile> subfolderUnits)
        {
            var baseFile = reconciled.FirstOrDefault();

            if (baseFile == null || baseFile.Id == 0)
            {
                return;
            }

            // The caller's copy can predate a scan this one waited for, which has
            // already set the pointer.
            game.GameFileId = _gameService.FindGame(game.Id)?.GameFileId ?? game.GameFileId;

            if (game.GameFileId != 0 &&
                (reconciled.Any(f => f.Id == game.GameFileId) || subfolderUnits.Any(f => f.Id == game.GameFileId)))
            {
                return;
            }

            _logger.Debug("Pointing {0} at base file record [{1}] {2}", game.Title, baseFile.Id, baseFile.RelativePath);
            game.GameFileId = baseFile.Id;
            _gameService.UpdateGame(game);
        }
    }
}
