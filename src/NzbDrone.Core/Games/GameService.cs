using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.AutoTagging;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.RomanNumerals;

namespace NzbDrone.Core.Games
{
    public interface IGameService
    {
        Game GetGame(int gameId);
        Game FindGame(int gameId);
        List<Game> GetGames(IEnumerable<int> gameIds);
        List<Game> FindGames(IEnumerable<int> gameIds);
        PagingSpec<Game> Paged(PagingSpec<Game> pagingSpec);
        Game AddGame(Game newGame);
        List<Game> AddGames(List<Game> newGames);

        // Primary identifier - Steam App ID
        Game FindBySteamAppId(int steamAppId);
        List<int> AllGameSteamAppIds();

        // Secondary identifiers
        Game FindByIgdbId(int igdbid);
        List<Game> FindByExternalIds(int igdbId, int steamAppId, int rawgId);
        List<int> AllGameIgdbIds();
        Game FindByRawgId(int rawgId);
        List<int> AllGameRawgIds();

        Game FindByTitle(string title);
        Game FindByTitle(string title, int year);
        Game FindByTitle(List<string> titles, int? year, List<string> otherTitles, List<Game> candidates);
        List<Game> FindByTitleCandidates(List<string> titles, out List<string> otherTitles);
        Game FindByPath(string path);
        Dictionary<int, string> AllGamePaths();
        bool GameExists(Game game);
        List<Game> GetGamesByFileId(int fileId);
        List<Game> GetGamesByCollectionIgdbId(int collectionId);
        List<Game> GetGamesBetweenDates(DateTime start, DateTime end, bool includeUnmonitored);
        PagingSpec<Game> GamesWithoutFiles(PagingSpec<Game> pagingSpec);
        void DeleteGame(int gameId, bool deleteFiles, bool addImportListExclusion = false);
        void DeleteGames(List<int> gameIds, bool deleteFiles, bool addImportListExclusion = false);
        List<Game> GetAllGames();
        Dictionary<int, List<int>> AllGameTags();
        Game UpdateGame(Game game);
        List<Game> UpdateGame(List<Game> games, bool useExistingRelativeFolder);
        void UpdateLastSearchTime(Game game);
        List<int> GetRecommendedIgdbIds();
        List<int> GetRecommendedRawgIds();
        bool GamePathExists(string folder);
        void RemoveAddOptions(Game game);
        bool UpdateTags(Game game);
        bool ExistsByMetadataId(int metadataId);
        HashSet<int> AllGameWithCollectionsIgdbIds();

        // DLC-related methods
        List<Game> GetDlcsForGame(int parentIgdbId);
        Game GetParentGame(int parentIgdbId);
        List<Game> GetAllDlcs();
        List<Game> GetMainGamesOnly();
    }

    public class GameService : IGameService, IHandle<GameFileAddedEvent>,
                                               IHandle<GameFileDeletedEvent>
    {
        private readonly IGameRepository _gameRepository;
        private readonly IConfigService _configService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IBuildGamePaths _gamePathBuilder;
        private readonly IAutoTaggingService _autoTaggingService;
        private readonly Logger _logger;

        public GameService(IGameRepository gameRepository,
                            IEventAggregator eventAggregator,
                            IConfigService configService,
                            IBuildGamePaths gamePathBuilder,
                            IAutoTaggingService autoTaggingService,
                            Logger logger)
        {
            _gameRepository = gameRepository;
            _eventAggregator = eventAggregator;
            _configService = configService;
            _gamePathBuilder = gamePathBuilder;
            _autoTaggingService = autoTaggingService;
            _logger = logger;
        }

        public Game GetGame(int gameId)
        {
            return _gameRepository.Get(gameId);
        }

        // Null when the game doesn't exist — for callers racing deletion
        // (event handlers, mid-command lookups) where missing isn't an error.
        public Game FindGame(int gameId)
        {
            return _gameRepository.Find(gameId);
        }

        public List<Game> GetGames(IEnumerable<int> gameIds)
        {
            return _gameRepository.Get(gameIds).ToList();
        }

        // The subset that still exists, no throw — FindGame's batch twin for
        // ids from queued commands that can race a delete.
        public List<Game> FindGames(IEnumerable<int> gameIds)
        {
            return _gameRepository.Find(gameIds);
        }

        public PagingSpec<Game> Paged(PagingSpec<Game> pagingSpec)
        {
            return _gameRepository.GetPaged(pagingSpec);
        }

        public Game AddGame(Game newGame)
        {
            var game = _gameRepository.Insert(newGame);

            _eventAggregator.PublishEvent(new GameAddedEvent(GetGame(game.Id)));

            return game;
        }

        public List<Game> AddGames(List<Game> newGames)
        {
            _gameRepository.InsertMany(newGames);

            _eventAggregator.PublishEvent(new GamesImportedEvent(newGames));

            return newGames;
        }

        public Game FindByTitle(string title)
        {
            var candidates = FindByTitleCandidates(new List<string> { title }, out var otherTitles);

            return ReturnSingleGameOrNull(FindMatches(new List<string> { title }, null, otherTitles, candidates));
        }

        public Game FindByTitle(string title, int year)
        {
            var candidates = FindByTitleCandidates(new List<string> { title }, out var otherTitles);

            return ReturnSingleGameOrNull(FindMatches(new List<string> { title }, year, otherTitles, candidates));
        }

        // Throws MultipleGamesFoundException when ambiguous: callers on the
        // parsing / tracked-download path catch it and surface the candidates.
        public Game FindByTitle(List<string> titles, int? year, List<string> otherTitles, List<Game> candidates)
        {
            return ReturnSingleGameOrThrow(FindMatches(titles, year, otherTitles, candidates));
        }

        private List<Game> FindMatches(List<string> titles, int? year, List<string> otherTitles, List<Game> candidates)
        {
            var cleanTitles = titles.Select(t => t.CleanGameTitle().ToLowerInvariant());

            var result = candidates.Where(x => cleanTitles.Contains(x.GameMetadata.Value.CleanTitle) || cleanTitles.Contains(x.GameMetadata.Value.CleanOriginalTitle))
                .AllWithYear(year)
                .ToList();

            if (result == null || result.Count == 0)
            {
                result =
                    candidates.Where(game => otherTitles.Contains(game.GameMetadata.Value.CleanTitle)).AllWithYear(year).ToList();
            }

            if (result == null || result.Count == 0)
            {
                result = candidates
                    .Where(m => m.GameMetadata.Value.AlternativeTitles.Any(t => cleanTitles.Contains(t.CleanTitle) ||
                                                        otherTitles.Contains(t.CleanTitle)))
                    .AllWithYear(year).ToList();
            }

            if (result == null || result.Count == 0)
            {
                result = candidates
                    .Where(m => m.GameMetadata.Value.Translations.Any(t => cleanTitles.Contains(t.CleanTitle) ||
                                                        otherTitles.Contains(t.CleanTitle)))
                    .AllWithYear(year).ToList();
            }

            return result;
        }

        public List<Game> FindByTitleCandidates(List<string> titles, out List<string> otherTitles)
        {
            var lookupTitles = new List<string>();
            otherTitles = new List<string>();

            foreach (var title in titles)
            {
                var cleanTitle = title.CleanGameTitle().ToLowerInvariant();
                var romanTitle = cleanTitle;
                var arabicTitle = cleanTitle;

                foreach (var arabicRomanNumeral in RomanNumeralParser.GetArabicRomanNumeralsMapping())
                {
                    var arabicNumber = arabicRomanNumeral.ArabicNumeralAsString;
                    var romanNumber = arabicRomanNumeral.RomanNumeral;

                    romanTitle = romanTitle.Replace(arabicNumber, romanNumber);
                    arabicTitle = arabicTitle.Replace(romanNumber, arabicNumber);
                }

                romanTitle = romanTitle.ToLowerInvariant();

                otherTitles.AddRange(new List<string> { arabicTitle, romanTitle });
                lookupTitles.AddRange(new List<string> { cleanTitle, arabicTitle, romanTitle });
            }

            return _gameRepository.FindByTitles(lookupTitles);
        }

        public Game FindByIgdbId(int igdbid)
        {
            return _gameRepository.FindByIgdbId(igdbid);
        }

        // Every entry for the title, one per platform (#150); FindByIgdbId
        // returns only the first. An id of 0 is unknown and matches nothing.
        public List<Game> FindByExternalIds(int igdbId, int steamAppId, int rawgId)
        {
            return _gameRepository.FindAllByExternalIds(igdbId, steamAppId, rawgId);
        }

        // Primary identifier - Steam App ID
        public Game FindBySteamAppId(int steamAppId)
        {
            return _gameRepository.FindBySteamAppId(steamAppId);
        }

        public List<int> AllGameSteamAppIds()
        {
            return _gameRepository.AllGameSteamAppIds();
        }

        // Secondary identifier - RAWG ID
        public Game FindByRawgId(int rawgId)
        {
            return _gameRepository.FindByRawgId(rawgId);
        }

        public List<int> AllGameRawgIds()
        {
            return _gameRepository.AllGameRawgIds();
        }

        public Game FindByPath(string path)
        {
            return _gameRepository.FindByPath(path);
        }

        public Dictionary<int, string> AllGamePaths()
        {
            return _gameRepository.AllGamePaths();
        }

        public List<int> AllGameIgdbIds()
        {
            return _gameRepository.AllGameIgdbIds();
        }

        public void DeleteGame(int gameId, bool deleteFiles, bool addImportListExclusion = false)
        {
            var game = _gameRepository.Get(gameId);

            _gameRepository.Delete(gameId);
            _eventAggregator.PublishEvent(new GamesDeletedEvent(new List<Game> { game }, deleteFiles, addImportListExclusion));
            _logger.Info("Deleted game {0}", game);
        }

        public void DeleteGames(List<int> gameIds, bool deleteFiles, bool addImportListExclusion = false)
        {
            var gamesToDelete = _gameRepository.Get(gameIds).ToList();

            _gameRepository.DeleteMany(gameIds);

            _eventAggregator.PublishEvent(new GamesDeletedEvent(gamesToDelete, deleteFiles, addImportListExclusion));

            foreach (var game in gamesToDelete)
            {
                _logger.Info("Deleted game {0}", game);
            }
        }

        public List<Game> GetAllGames()
        {
            return _gameRepository.All().ToList();
        }

        public Dictionary<int, List<int>> AllGameTags()
        {
            return _gameRepository.AllGameTags();
        }

        public Game UpdateGame(Game game)
        {
            var storedGame = GetGame(game.Id);

            UpdateTags(game);

            if (game.Path.IsNotNullOrWhiteSpace())
            {
                game.Path = game.Path.CollapseSeparators();
            }

            var updatedGame = _gameRepository.Update(game);
            _eventAggregator.PublishEvent(new GameEditedEvent(updatedGame, storedGame));

            return updatedGame;
        }

        public List<Game> UpdateGame(List<Game> games, bool useExistingRelativeFolder)
        {
            _logger.Debug("Updating {0} games", games.Count);

            foreach (var m in games)
            {
                _logger.Trace("Updating: {0}", m.Title);

                if (!m.RootFolderPath.IsNullOrWhiteSpace())
                {
                    m.Path = _gamePathBuilder.BuildPath(m, useExistingRelativeFolder);

                    _logger.Trace("Changing path for {0} to {1}", m.Title, m.Path);
                }
                else
                {
                    _logger.Trace("Not changing path for: {0}", m.Title);
                }

                UpdateTags(m);
            }

            _gameRepository.UpdateMany(games);
            _logger.Debug("{0} games updated", games.Count);
            _eventAggregator.PublishEvent(new GamesBulkEditedEvent(games));

            return games;
        }

        public void UpdateLastSearchTime(Game game)
        {
            _gameRepository.SetFields(game, e => e.LastSearchTime);
        }

        public bool GamePathExists(string folder)
        {
            return _gameRepository.GamePathExists(folder);
        }

        public void RemoveAddOptions(Game game)
        {
            _gameRepository.SetFields(game, s => s.AddOptions);
        }

        public bool UpdateTags(Game game)
        {
            _logger.Trace("Updating tags for {0}", game);

            var tagsAdded = new HashSet<int>();
            var tagsRemoved = new HashSet<int>();
            var changes = _autoTaggingService.GetTagChanges(game);

            foreach (var tag in changes.TagsToRemove)
            {
                if (game.Tags.Contains(tag))
                {
                    game.Tags.Remove(tag);
                    tagsRemoved.Add(tag);
                }
            }

            foreach (var tag in changes.TagsToAdd)
            {
                if (!game.Tags.Contains(tag))
                {
                    game.Tags.Add(tag);
                    tagsAdded.Add(tag);
                }
            }

            if (tagsAdded.Any() || tagsRemoved.Any())
            {
                _logger.Debug("Updated tags for '{0}'. Added: {1}, Removed: {2}", game.Title, tagsAdded.Count, tagsRemoved.Count);

                return true;
            }

            _logger.Debug("Tags not updated for '{0}'", game.Title);

            return false;
        }

        public List<Game> GetGamesByFileId(int fileId)
        {
            return _gameRepository.GetGamesByFileId(fileId);
        }

        public List<Game> GetGamesByCollectionIgdbId(int collectionId)
        {
            return _gameRepository.GetGamesByCollectionIgdbId(collectionId);
        }

        public List<Game> GetGamesBetweenDates(DateTime start, DateTime end, bool includeUnmonitored)
        {
            var games = _gameRepository.GamesBetweenDates(start.ToUniversalTime(), end.ToUniversalTime(), includeUnmonitored);

            return games;
        }

        public PagingSpec<Game> GamesWithoutFiles(PagingSpec<Game> pagingSpec)
        {
            var gameResult = _gameRepository.GamesWithoutFiles(pagingSpec);

            return gameResult;
        }

        public bool GameExists(Game game)
        {
            Game result = null;

            // Primary identifier - Steam App ID
            if (game.SteamAppId != 0)
            {
                result = _gameRepository.FindBySteamAppId(game.SteamAppId);
                if (result != null)
                {
                    return true;
                }
            }

            // Secondary identifier - IGDB ID
            if (game.IgdbId != 0)
            {
                result = _gameRepository.FindByIgdbId(game.IgdbId);
                if (result != null)
                {
                    return true;
                }
            }

            // Secondary identifier - RAWG ID
            if (game.RawgId != 0)
            {
                result = _gameRepository.FindByRawgId(game.RawgId);
                if (result != null)
                {
                    return true;
                }
            }

            if (game.Title.IsNotNullOrWhiteSpace())
            {
                if (game.Year > 1850)
                {
                    result = FindByTitle(game.Title.CleanGameTitle(), game.Year);
                    if (result != null)
                    {
                        return true;
                    }
                }
                else
                {
                    result = FindByTitle(game.Title.CleanGameTitle());
                    if (result != null)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public List<int> GetRecommendedIgdbIds()
        {
            return _gameRepository.GetIgdbRecommendations();
        }

        public List<int> GetRecommendedRawgIds()
        {
            return _gameRepository.GetRawgRecommendations();
        }

        public bool ExistsByMetadataId(int metadataId)
        {
            return _gameRepository.ExistsByMetadataId(metadataId);
        }

        public HashSet<int> AllGameWithCollectionsIgdbIds()
        {
            return _gameRepository.AllGameWithCollectionsIgdbIds();
        }

        public List<Game> GetDlcsForGame(int parentIgdbId)
        {
            return _gameRepository.GetDlcsForGame(parentIgdbId);
        }

        public Game GetParentGame(int parentIgdbId)
        {
            return _gameRepository.GetParentGame(parentIgdbId);
        }

        public List<Game> GetAllDlcs()
        {
            return _gameRepository.GetAllDlcs();
        }

        public List<Game> GetMainGamesOnly()
        {
            return _gameRepository.GetMainGamesOnly();
        }

        // Ambiguous (same title, different years, none picked by the year) is
        // treated as no match, so the caller falls back to "pick manually".
        private Game ReturnSingleGameOrNull(List<Game> games)
        {
            if (games.Count == 1)
            {
                return games.First();
            }

            if (games.Count > 1)
            {
                _logger.Debug("Found {0} games matching the title, treating as no match: {1}", games.Count, string.Join(",", games));
            }

            return null;
        }

        private Game ReturnSingleGameOrThrow(List<Game> games)
        {
            if (games.Count == 0)
            {
                return null;
            }

            if (games.Count == 1)
            {
                return games.First();
            }

            throw new MultipleGamesFoundException(games, "Expected one game, but found {0}. Matching games: {1}", games.Count, string.Join(",", games));
        }

        // Runs before every other GameFileAddedEvent handler: this is the
        // handler that assigns the imported file as the game's primary file, and
        // handlers after it read that state. Without the ordering the
        // post-import update search (#210) could be queued first and start
        // while GameFileId was still 0, so every update release in it was
        // rejected as "requires base game (none on disk)" (#216).
        [EventHandleOrder(EventHandleOrder.First)]
        public void Handle(GameFileAddedEvent message)
        {
            var game = message.GameFile.Game;

            if (game == null)
            {
                // Find, not Get, upstream: the game can be deleted mid-import.
                return;
            }

            // Base imports (the game folder itself is the file) always
            // become the primary file. Subfolder units (Updates/<version>,
            // imported alongside the base) only claim primary when the game has
            // no file yet — an update must not displace the base game.
            //
            // Take the current primary from the stored row rather than the
            // attached Game: an upgrade deletes the file it replaces first, and
            // that delete already cleared GameFileId on the row while the copy
            // the importer carries still points at the deleted file. Trusting
            // the stale copy makes a plain replacement look like an alongside
            // import, leaving the game with no primary file at all.
            var stored = _gameRepository.Find(game.Id);
            var storedGameFileId = stored?.GameFileId ?? game.GameFileId;

            // An update or DLC imported before any base does not keep the pointer
            var takesOverFromAddOn = stored?.GameFile != null &&
                                     !GameFileUnit.IsBase(stored.GameFile) &&
                                     GameFileUnit.IsBase(message.GameFile);

            if (message.GameFile.IsFolder(game) || storedGameFileId == 0 || takesOverFromAddOn)
            {
                game.GameFileId = message.GameFile.Id;
                _gameRepository.Update(game);

                _logger.Info("Assigning file [{0}] to game [{1}]", message.GameFile.RelativePath, message.GameFile.Game);
            }
            else
            {
                _logger.Info("Imported additional file [{0}] alongside existing primary for game [{1}]", message.GameFile.RelativePath, message.GameFile.Game);
            }
        }

        public void Handle(GameFileDeletedEvent message)
        {
            foreach (var game in GetGamesByFileId(message.GameFile.Id))
            {
                _logger.Debug("Detaching game {0} from file.", game.Id);
                game.GameFileId = 0;

                if (message.Reason != DeleteMediaFileReason.Upgrade && _configService.AutoUnmonitorPreviouslyDownloadedGames)
                {
                    game.Monitored = false;
                }

                UpdateGame(game);
            }
        }
    }
}
