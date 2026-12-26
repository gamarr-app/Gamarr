using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Organizer;

namespace NzbDrone.Core.RomCatalog
{
    public interface INoIntroVerificationService
    {
        NoIntroVerificationReport GetReport();
    }

    public class NoIntroVerificationReport
    {
        // Whether any catalog has loaded entries at all.
        public bool HasCatalogs { get; set; }

        // Game files a check would look at now.
        public int FileCount { get; set; }

        public List<NoIntroVerificationResult> Results { get; set; }
    }

    /// <summary>
    /// Checks the game files Gamarr knows about against the No-Intro catalogs.
    /// The user's files are only ever read.
    /// </summary>
    public class NoIntroVerificationService : INoIntroVerificationService, IExecute<CheckRomsCommand>
    {
        private readonly INoIntroCatalogEntryRepository _entryRepository;
        private readonly INoIntroCatalogHashRepository _catalogHashRepository;
        private readonly INoIntroVerificationResultRepository _resultRepository;
        private readonly IGameFileHashRepository _fileHashRepository;
        private readonly IGameFileHashService _fileHashService;
        private readonly IGameService _gameService;
        private readonly IMediaFileService _mediaFileService;
        private readonly INamingConfigService _namingConfigService;
        private readonly IDiskProvider _diskProvider;
        private readonly ICommandResultReporter _commandResultReporter;
        private readonly Logger _logger;

        public NoIntroVerificationService(INoIntroCatalogEntryRepository entryRepository,
                                          INoIntroCatalogHashRepository catalogHashRepository,
                                          INoIntroVerificationResultRepository resultRepository,
                                          IGameFileHashRepository fileHashRepository,
                                          IGameFileHashService fileHashService,
                                          IGameService gameService,
                                          IMediaFileService mediaFileService,
                                          INamingConfigService namingConfigService,
                                          IDiskProvider diskProvider,
                                          ICommandResultReporter commandResultReporter,
                                          Logger logger)
        {
            _entryRepository = entryRepository;
            _catalogHashRepository = catalogHashRepository;
            _resultRepository = resultRepository;
            _fileHashRepository = fileHashRepository;
            _fileHashService = fileHashService;
            _gameService = gameService;
            _mediaFileService = mediaFileService;
            _namingConfigService = namingConfigService;
            _diskProvider = diskProvider;
            _commandResultReporter = commandResultReporter;
            _logger = logger;
        }

        /// <remarks>Database only, so it is safe on a request path.</remarks>
        public NoIntroVerificationReport GetReport()
        {
            var platforms = _entryRepository.GetPlatformFamilies()
                .Where(x => x != PlatformFamily.Unknown)
                .ToHashSet();
            var games = GetGames(platforms.Contains);
            var gameIdByFileId = _mediaFileService.GetFilesByGames(games.Keys).ToDictionary(x => x.Id, x => x.GameId);
            var results = new List<NoIntroVerificationResult>();

            // A file or game removed since the run takes its result with it.
            foreach (var result in _resultRepository.All())
            {
                if (gameIdByFileId.TryGetValue(result.GameFileId, out var gameId))
                {
                    result.GameId = gameId;
                    results.Add(result);
                }
            }

            return new NoIntroVerificationReport
            {
                HasCatalogs = platforms.Count > 0,
                FileCount = gameIdByFileId.Count,
                Results = results
            };
        }

        public void Execute(CheckRomsCommand message)
        {
            var coverage = new NoIntroCatalogCoverage(_entryRepository.All(), _catalogHashRepository.All());
            var games = GetGames(coverage.Covers);
            var files = _mediaFileService.GetFilesByGames(games.Keys);
            var storedHashes = _fileHashRepository.GetByGameFileIds(files.Select(x => x.Id).ToList())
                .ToDictionary(x => x.GameFileId);
            var renameProfile = _namingConfigService.GetConfig().RenameProfile;
            var checks = new List<FileCheck>();

            foreach (var file in files)
            {
                _logger.ProgressInfo("Checking ROM {0} of {1}", checks.Count + 1, files.Count);

                storedHashes.TryGetValue(file.Id, out var stored);
                checks.Add(Check(file, games[file.GameId], stored, coverage, renameProfile));
            }

            foreach (var duplicates in checks.Where(x => x.EntryId.HasValue).GroupBy(x => x.EntryId).Where(x => x.Count() > 1))
            {
                foreach (var check in duplicates)
                {
                    check.Result.IsDuplicate = true;
                }
            }

            var results = checks.Select(x => x.Result).ToList();

            // An unmounted share looks like every file having gone. Keep what
            // the last run found rather than replacing it with that.
            if (results.Count > 0 &&
                results.All(x => x.Reason == NoIntroVerificationReason.Missing) &&
                _resultRepository.HasItems())
            {
                _logger.Warn("ROM check found none of the {0} files on disk. Is the storage mounted? The previous results were kept.", results.Count);
                _commandResultReporter.Report(CommandResult.Unsuccessful);

                return;
            }

            _resultRepository.ReplaceAll(results);

            _logger.ProgressInfo("ROM check complete, {0} files", results.Count);
        }

        private Dictionary<int, Game> GetGames(Func<PlatformFamily, bool> isCovered)
        {
            return _gameService.GetAllGames()
                .Where(x => isCovered(x.Platform))
                .ToDictionary(x => x.Id);
        }

        private FileCheck Check(GameFile file, Game game, GameFileHash stored, NoIntroCatalogCoverage coverage, RenameProfile renameProfile)
        {
            var result = new NoIntroVerificationResult
            {
                GameFileId = file.Id,
                RelativePath = file.RelativePath ?? string.Empty,
                CheckedAt = DateTime.UtcNow
            };

            var path = string.Empty;

            try
            {
                path = file.GetPath(game);

                if (file.IsFolder(game))
                {
                    result.RelativePath = game.GetFolderRelativePath();

                    return NotChecked(result, NoIntroVerificationReason.Folder);
                }

                if (_diskProvider.FolderExists(path))
                {
                    return NotChecked(result, NoIntroVerificationReason.Folder);
                }

                if (!_diskProvider.FileExists(path))
                {
                    return NotChecked(result, NoIntroVerificationReason.Missing);
                }

                if (GameArchiveFiles.IsArchiveFile(path) && !RomPayload.IsZip(path))
                {
                    return NotChecked(result, NoIntroVerificationReason.UnsupportedArchive);
                }

                using var payload = RomPayload.Open(_diskProvider, path);
                var notComparable = coverage.WhyNotComparable(game.Platform, payload.FileName);

                if (notComparable != NoIntroVerificationReason.None)
                {
                    return NotChecked(result, notComparable);
                }

                var dump = _fileHashService.GetHash(file.Id, path, payload, stored);

                return Compare(result, game, Path.GetFileName(path), dump, coverage, renameProfile);
            }
            catch (RomPayloadException ex)
            {
                _logger.Debug(ex, "Unable to check ROM {0}", path);

                return NotChecked(result, ex.Reason);
            }
            catch (Exception ex) when (ex is not DbException)
            {
                // One locked or broken file never ends the run. A database
                // failure does, and leaves the previous results in place.
                _logger.Warn(ex, "Unable to read ROM {0}", path);

                return NotChecked(result, NoIntroVerificationReason.Unreadable);
            }
        }

        private static FileCheck Compare(NoIntroVerificationResult result,
                                         Game game,
                                         string fileName,
                                         GameFileHash dump,
                                         NoIntroCatalogCoverage coverage,
                                         RenameProfile renameProfile)
        {
            var matches = coverage.FindMatches(dump);

            if (matches.Count == 0)
            {
                result.Status = NoIntroVerificationStatus.Unknown;
                result.Reason = coverage.HasEntryNamed(game.Platform, fileName)
                    ? NoIntroVerificationReason.ContentsDiffer
                    : NoIntroVerificationReason.None;

                return new FileCheck(result, null);
            }

            // The same dump can be listed by several catalogs. Prefer the entry
            // that goes by the file's name, then one of the game's platform.
            var entry = matches.Select(x => coverage.GetEntry(x.CatalogEntryId))
                .OrderByDescending(x => NoIntroRenameProfileEvaluator.MatchesProfile(x, fileName, renameProfile))
                .ThenByDescending(x => x.PlatformFamily == game.Platform)
                .ThenBy(x => x.SystemKey, StringComparer.Ordinal)
                .ThenBy(x => x.CanonicalName, StringComparer.Ordinal)
                .First();

            if (matches.Any(x => x.IsBadDump))
            {
                result.Status = NoIntroVerificationStatus.BadDump;
            }
            else
            {
                result.Status = NoIntroRenameProfileEvaluator.MatchesProfile(entry, fileName, renameProfile)
                    ? NoIntroVerificationStatus.Verified
                    : NoIntroVerificationStatus.NameMismatch;
            }

            result.ExpectedFileName = NoIntroRenameProfileEvaluator.GetExpectedFileName(entry, fileName, renameProfile);

            return new FileCheck(result, entry.Id);
        }

        private static FileCheck NotChecked(NoIntroVerificationResult result, NoIntroVerificationReason reason)
        {
            result.Status = NoIntroVerificationStatus.NotChecked;
            result.Reason = reason;

            return new FileCheck(result, null);
        }

        private sealed class FileCheck
        {
            public FileCheck(NoIntroVerificationResult result, int? entryId)
            {
                Result = result;
                EntryId = entryId;
            }

            public NoIntroVerificationResult Result { get; }
            public int? EntryId { get; }
        }
    }
}
