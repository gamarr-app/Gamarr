using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Parser.RomanNumerals;

namespace NzbDrone.Core.Parser
{
    public interface IParsingService
    {
        Game GetGame(string title);
        RemoteGame Map(ParsedGameInfo parsedGameInfo, int steamAppId, int igdbId, SearchCriteriaBase searchCriteria = null);
        RemoteGame Map(ParsedGameInfo parsedGameInfo, int gameId);
        ParsedGameInfo ParseMinimalPathGameInfo(string path);
    }

    public class ParsingService : IParsingService
    {
        private static HashSet<ArabicRomanNumeral> _arabicRomanNumeralMappings;

        private readonly IGameService _gameService;
        private readonly IReleaseTitleMatcher _releaseTitleMatcher;
        private readonly Logger _logger;

        public ParsingService(IGameService gameService,
                              IReleaseTitleMatcher releaseTitleMatcher,
                              Logger logger)
        {
            _gameService = gameService;
            _releaseTitleMatcher = releaseTitleMatcher;
            _logger = logger;

            if (_arabicRomanNumeralMappings == null)
            {
                _arabicRomanNumeralMappings = RomanNumeralParser.GetArabicRomanNumeralsMapping();
            }
        }

        public ParsedGameInfo ParseMinimalPathGameInfo(string path)
        {
            var fileInfo = new FileInfo(path);

            var result = Parser.ParseGameTitle(fileInfo.Name, true);

            if (result == null)
            {
                _logger.Debug("Attempting to parse game info using directory and file names. '{0}'", fileInfo.Directory.Name);
                result = Parser.ParseGameTitle(fileInfo.Directory.Name + " " + fileInfo.Name);
            }

            if (result == null)
            {
                _logger.Debug("Attempting to parse game info using directory name. '{0}'", fileInfo.Directory.Name);
                result = Parser.ParseGameTitle(fileInfo.Directory.Name + fileInfo.Extension);
            }

            return result;
        }

        public Game GetGame(string title)
        {
            var parsedGameInfo = Parser.ParseGameTitle(title);

            if (parsedGameInfo == null)
            {
                return _gameService.FindByTitle(title);
            }

            var result = TryGetGameByTitleAndOrYear(parsedGameInfo);

            if (result != null)
            {
                return result.Game;
            }

            return _releaseTitleMatcher.FindByTitlePrefix(parsedGameInfo);
        }

        public RemoteGame Map(ParsedGameInfo parsedGameInfo, int steamAppId, int igdbId, SearchCriteriaBase searchCriteria = null)
        {
            return Map(parsedGameInfo, steamAppId, igdbId, null, searchCriteria);
        }

        // FindGame, not GetGame: the only callers are the tracked-download resolver's
        // grab-history fallbacks, where the id comes from history and the game may since
        // have been deleted. That is an unresolved download, not an exception — GetGame
        // would throw and surface as the misleading "Unable to parse game from title".
        public RemoteGame Map(ParsedGameInfo parsedGameInfo, int gameId)
        {
            return new RemoteGame
            {
                ParsedGameInfo = parsedGameInfo,
                Game = _gameService.FindGame(gameId)
            };
        }

        private RemoteGame Map(ParsedGameInfo parsedGameInfo, int steamAppId, int igdbId, Game game, SearchCriteriaBase searchCriteria)
        {
            var remoteGame = new RemoteGame
            {
                ParsedGameInfo = parsedGameInfo
            };

            if (game == null)
            {
                var gameMatch = FindGame(parsedGameInfo, steamAppId, igdbId, searchCriteria);

                if (gameMatch != null)
                {
                    game = gameMatch.Game;
                    remoteGame.GameMatchType = gameMatch.MatchType;
                }
            }

            if (game != null)
            {
                remoteGame.Game = game;
            }

            remoteGame.Languages = parsedGameInfo.Languages;

            if (searchCriteria != null)
            {
                remoteGame.GameRequested = remoteGame.Game?.Id == searchCriteria.Game?.Id;
            }

            return remoteGame;
        }

        private FindGameResult FindGame(ParsedGameInfo parsedGameInfo, int steamAppId, int igdbId, SearchCriteriaBase searchCriteria)
        {
            FindGameResult result = null;

            // Primary identifier - Steam App ID (try first)
            if (steamAppId > 0)
            {
                result = TryGetGameBySteamAppId(parsedGameInfo, steamAppId);
            }

            // Secondary identifier - IGDB ID (fallback)
            if (result == null && igdbId > 0)
            {
                result = TryGetGameByIgdbId(parsedGameInfo, igdbId);
            }

            if (result == null)
            {
                if (searchCriteria != null)
                {
                    result = TryGetGameBySearchCriteria(parsedGameInfo, steamAppId, igdbId, searchCriteria);
                }
                else
                {
                    result = TryGetGameByTitleAndOrYear(parsedGameInfo);
                }
            }

            // RSS has no search criteria; base-requiring releases still need
            // the prefix fallback to find their game (#149).
            if (result == null)
            {
                var prefixMatch = _releaseTitleMatcher.FindByTitlePrefix(parsedGameInfo);

                if (prefixMatch != null)
                {
                    result = new FindGameResult(prefixMatch, GameMatchType.Title);
                }
            }

            if (result == null)
            {
                _logger.Debug($"No matching game for titles '{string.Join(", ", parsedGameInfo.GameTitles)} ({parsedGameInfo.Year})'");
            }
            else
            {
                // Every mapped release has to carry a match line. An update
                // release that was approved for a game with nothing logged
                // about WHY is unauditable, and that silence was half of #211:
                // the wrong grab was invisible in a trace log until it landed.
                _logger.Debug("Matched release '{0}' ({1}) to game '{2}' by {3}", parsedGameInfo.PrimaryGameTitle, parsedGameInfo.ContentType, result.Game.Title, result.MatchType);
            }

            return result;
        }

        /// <summary>
        /// Try to find game by Steam App ID - primary identifier
        /// </summary>
        private FindGameResult TryGetGameBySteamAppId(ParsedGameInfo parsedGameInfo, int steamAppId)
        {
            var game = _gameService.FindBySteamAppId(steamAppId);

            // Should fix practically all problems, where indexer is shite at adding correct IDs to games.
            if (game != null && (parsedGameInfo.Year < 1800 || game.GameMetadata.Value.HasReleaseYear(parsedGameInfo.Year)))
            {
                return new FindGameResult(game, GameMatchType.Id);
            }

            return null;
        }

        /// <summary>
        /// Try to find game by IGDB ID - secondary identifier
        /// </summary>
        private FindGameResult TryGetGameByIgdbId(ParsedGameInfo parsedGameInfo, int igdbId)
        {
            var game = _gameService.FindByIgdbId(igdbId);

            // Should fix practically all problems, where indexer is shite at adding correct IDs to games.
            if (game != null && (parsedGameInfo.Year < 1800 || game.GameMetadata.Value.HasReleaseYear(parsedGameInfo.Year)))
            {
                return new FindGameResult(game, GameMatchType.Id);
            }

            return null;
        }

        private FindGameResult TryGetGameByTitleAndOrYear(ParsedGameInfo parsedGameInfo)
        {
            var candidates = _gameService.FindByTitleCandidates(parsedGameInfo.GameTitles, out var otherTitles);

            Game gameByTitleAndOrYear;
            if (parsedGameInfo.Year > 1800)
            {
                var namedForTheYear = _releaseTitleMatcher.FindByTitleIncludingYear(parsedGameInfo);

                if (namedForTheYear != null)
                {
                    return namedForTheYear;
                }

                gameByTitleAndOrYear = _releaseTitleMatcher.FindByTitleForPlatform(parsedGameInfo.GameTitles, parsedGameInfo.Year, otherTitles, candidates, parsedGameInfo.Platform);
                if (gameByTitleAndOrYear != null)
                {
                    return new FindGameResult(gameByTitleAndOrYear, GameMatchType.Title);
                }

                return _releaseTitleMatcher.FindByTitleWithoutEdition(parsedGameInfo);
            }

            gameByTitleAndOrYear = _releaseTitleMatcher.FindByTitleForPlatform(parsedGameInfo.GameTitles, null, otherTitles, candidates, parsedGameInfo.Platform);
            if (gameByTitleAndOrYear != null)
            {
                return new FindGameResult(gameByTitleAndOrYear, GameMatchType.Title);
            }

            return _releaseTitleMatcher.FindByTitleWithoutEdition(parsedGameInfo);
        }

        private FindGameResult TryGetGameBySearchCriteria(ParsedGameInfo parsedGameInfo, int steamAppId, int igdbId, SearchCriteriaBase searchCriteria)
        {
            Game possibleGame = null;

            var possibleTitles = new List<string>
            {
                searchCriteria.Game.GameMetadata.Value.CleanTitle
            };
            possibleTitles.AddIfNotNull(searchCriteria.Game.GameMetadata.Value.CleanOriginalTitle);
            possibleTitles.AddRange(searchCriteria.Game.GameMetadata.Value.AlternativeTitles.Select(t => t.CleanTitle));
            possibleTitles.AddRange(searchCriteria.Game.GameMetadata.Value.Translations.Select(t => t.CleanTitle));

            possibleTitles.AddRange(ReleaseTitleRules.Switch2EditionTitles(parsedGameInfo, searchCriteria.Game));

            // The parser reads a trailing edition ("Final Cut") out of the title,
            // so a game whose name ends in it needs the edition put back on, the
            // same way #209 puts back a year. It has to produce the game's WHOLE
            // clean title, so this stays an exact match.
            var cleanTitles = parsedGameInfo.GameTitles
                .Concat(ReleaseTitleRules.TitlesIncludingEdition(parsedGameInfo))
                .Select(t => t.CleanGameTitle())
                .ToArray();

            if (possibleTitles.Any(pt =>
                cleanTitles.Contains(pt)
                || _arabicRomanNumeralMappings.Any(mn =>
                    cleanTitles.Contains(pt.Replace(mn.ArabicNumeralAsString, mn.RomanNumeralLowerCase))
                    || cleanTitles.Any(t => t.Replace(mn.ArabicNumeralAsString, mn.RomanNumeralLowerCase) == pt))))
            {
                possibleGame = searchCriteria.Game;
            }

            if (possibleGame != null)
            {
                if (parsedGameInfo.Year < 1800 || possibleGame.GameMetadata.Value.HasReleaseYear(parsedGameInfo.Year))
                {
                    _logger.Debug("Matched release '{0}' to searched game '{1}' by exact title", parsedGameInfo.PrimaryGameTitle, possibleGame.Title);

                    return new FindGameResult(possibleGame, GameMatchType.Title);
                }
            }

            var otherMatch = _releaseTitleMatcher.MatchSearchedGame(parsedGameInfo, searchCriteria.Game, possibleTitles, cleanTitles, possibleGame != null);

            if (otherMatch != null)
            {
                return otherMatch;
            }

            // Primary identifier - Steam App ID
            if (steamAppId > 0 && steamAppId == searchCriteria.Game.SteamAppId)
            {
                return new FindGameResult(searchCriteria.Game, GameMatchType.Id);
            }

            // Secondary identifier - IGDB ID
            if (igdbId > 0 && igdbId == searchCriteria.Game.IgdbId)
            {
                return new FindGameResult(searchCriteria.Game, GameMatchType.Id);
            }

            return null;
        }
    }
}
