using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    public interface IReleaseTitleMatcher
    {
        Game FindByTitleForPlatform(List<string> titles, int? year, List<string> otherTitles, List<Game> candidates, PlatformFamily releasePlatform);
        FindGameResult FindByTitleIncludingYear(ParsedGameInfo parsedGameInfo);
        FindGameResult FindByTitleWithoutEdition(ParsedGameInfo parsedGameInfo);
        Game FindByTitlePrefix(ParsedGameInfo parsedGameInfo);
        FindGameResult MatchSearchedGame(ParsedGameInfo parsedGameInfo, Game searchedGame, List<string> possibleTitles, string[] cleanTitles, bool titleMatched);
    }

    /// <summary>
    /// The ways a release finds its game in the library beyond the exact title
    /// and year lookup <see cref="ParsingService"/> shares with Radarr: the
    /// platform, an edition, a year in the game's own name, and add-ons.
    /// </summary>
    public class ReleaseTitleMatcher : IReleaseTitleMatcher
    {
        private readonly IGameService _gameService;
        private readonly Logger _logger;

        public ReleaseTitleMatcher(IGameService gameService, Logger logger)
        {
            _gameService = gameService;
            _logger = logger;
        }

        // Same title once per platform (#150): when the title matches several
        // library entries, let the release's parsed platform pick one before
        // giving up with MultipleGamesFoundException. Every caller that
        // catches that exception (decision maker, tracked/completed
        // downloads, import, manual import) comes through here.
        public Game FindByTitleForPlatform(List<string> titles, int? year, List<string> otherTitles, List<Game> candidates, PlatformFamily releasePlatform)
        {
            try
            {
                return _gameService.FindByTitle(titles, year, otherTitles, candidates);
            }
            catch (MultipleGamesFoundException e)
            {
                var game = GamePlatformMatcher.SelectForReleasePlatform(e.Games, releasePlatform);

                if (game == null)
                {
                    throw;
                }

                _logger.Debug("Title matched {0} library entries, release platform {1} picked '{2}' ({3})", e.Games.Count, releasePlatform, game.Title, game.Platform);

                return game;
            }
        }

        // The number the parser read as the release year may be part of
        // the game's own name - "<Game> 2020" is an IGDB entry that came
        // out in 2019 - and then neither the title (it lost the number)
        // nor the year (it is not the release year) matches (#209). So
        // put the number back on the title and look THAT up first: it
        // only matches a game actually named that way, which is a
        // stronger statement than a title match whose year happens to
        // agree.
        public FindGameResult FindByTitleIncludingYear(ParsedGameInfo parsedGameInfo)
        {
            var titlesIncludingYear = ReleaseTitleRules.TitlesIncludingYear(parsedGameInfo);
            var yearCandidates = _gameService.FindByTitleCandidates(titlesIncludingYear, out var yearOtherTitles);
            var gameByTitleIncludingYear = FindByTitleForPlatform(titlesIncludingYear, null, yearOtherTitles, yearCandidates, parsedGameInfo.Platform);

            if (gameByTitleIncludingYear != null)
            {
                _logger.Debug("Matched release '{0}' to game '{1}': {2} is part of the game's own title, not the release year", parsedGameInfo.PrimaryGameTitle, gameByTitleIncludingYear.Title, parsedGameInfo.Year);

                return new FindGameResult(gameByTitleIncludingYear, GameMatchType.Title);
            }

            return null;
        }

        // The RSS counterpart of the edition rule in MatchSearchedGame:
        // the game whose title is the release's title less its edition. The
        // game's year is checked the same way as for any title (the release's
        // year, when it has one, has to be one the game came out in).
        public FindGameResult FindByTitleWithoutEdition(ParsedGameInfo parsedGameInfo)
        {
            var titles = ReleaseTitleRules.TitlesWithoutEditionSuffix(parsedGameInfo);

            if (titles.Count == 0)
            {
                return null;
            }

            var candidates = _gameService.FindByTitleCandidates(titles, out var otherTitles);
            var year = parsedGameInfo.Year >= 1800 ? parsedGameInfo.Year : (int?)null;
            var game = FindByTitleForPlatform(titles, year, otherTitles, candidates, parsedGameInfo.Platform);

            if (game == null)
            {
                return null;
            }

            var cleanTitle = titles.Select(t => t.CleanGameTitle()).OrderByDescending(t => t.Length).First();

            if (AnotherGameIsACloserTitleMatch(parsedGameInfo, game, cleanTitle))
            {
                return null;
            }

            _logger.Debug("Matched release '{0}' to game '{1}': the release is an edition of it", parsedGameInfo.PrimaryGameTitle, game.Title);

            return new FindGameResult(game, GameMatchType.Title);
        }

        // DLC/update/season-pass titles embed the addon's own name
        // ("Hades The Blood Price"), so the exact-title lookup fails.
        // For base-requiring content, match the library game whose clean
        // title is the longest PREFIX of the release's clean title (#149) —
        // but only where the release's title continues into an add-on marker
        // at that point, and never over a game that matches exactly (#206).
        public Game FindByTitlePrefix(ParsedGameInfo parsedGameInfo)
        {
            if (!parsedGameInfo.ContentType.RequiresBaseGame())
            {
                return null;
            }

            var cleanReleaseTitle = parsedGameInfo.PrimaryGameTitle.CleanGameTitle();

            var candidates = (_gameService.GetAllGames() ?? new List<Game>())
                .Where(g => g.GameMetadata.Value.CleanTitle.IsNotNullOrWhiteSpace() &&
                            cleanReleaseTitle.StartsWith(g.GameMetadata.Value.CleanTitle))
                .OrderByDescending(g => g.GameMetadata.Value.CleanTitle.Length)
                .ToList();

            // Prefer an exact title match: a release whose own title is a known
            // game belongs to that game, not to a shorter title it starts with.
            //
            // The same title can be in the library once per platform (#150), so
            // what matches is a set of entries and the release's platform picks
            // between them, exactly as for any other title lookup.
            var exactMatches = candidates.Where(g => g.GameMetadata.Value.CleanTitle == cleanReleaseTitle).ToList();

            if (exactMatches.Any())
            {
                return PickForReleasePlatform(exactMatches, parsedGameInfo.Platform);
            }

            var firstPrefixMatch = candidates.FirstOrDefault(g => ReleaseTitleRules.IsAddonOfGameTitle(parsedGameInfo, g.GameMetadata.Value.CleanTitle));

            if (firstPrefixMatch == null)
            {
                return null;
            }

            // Candidates are ordered longest title first, so the entries sharing the
            // first match's title are the one game, once per platform.
            var prefixMatches = candidates.Where(g => g.GameMetadata.Value.CleanTitle == firstPrefixMatch.GameMetadata.Value.CleanTitle).ToList();
            var prefixMatch = PickForReleasePlatform(prefixMatches, parsedGameInfo.Platform);

            _logger.Debug("Matched base-requiring release '{0}' to game '{1}' by title prefix", parsedGameInfo.PrimaryGameTitle, prefixMatch.Title);

            return prefixMatch;
        }

        // The searched game's other claims on a release whose title is not
        // simply its own. titleMatched says the title was the game's but the
        // release's year was not.
        public FindGameResult MatchSearchedGame(ParsedGameInfo parsedGameInfo, Game searchedGame, List<string> possibleTitles, string[] cleanTitles, bool titleMatched)
        {
            // An edition-named game whose release carries the ORIGINAL game's year:
            // "Disco Elysium: The Final Cut" (2021) is released as "Disco Elysium
            // The Final Cut (2019)", the year of the game it is an edition of. The
            // release's title has to equal the game's WHOLE title and that title
            // has to name an edition, and only an EARLIER year is forgiven - so a
            // remake that shares a plain title ("<Game> (2023)" against "<Game>"
            // from 2005), or a later year, is still rejected.
            if (titleMatched &&
                parsedGameInfo.Year >= 1800 &&
                parsedGameInfo.Year < searchedGame.GameMetadata.Value.Year &&
                cleanTitles.Contains(searchedGame.GameMetadata.Value.CleanTitle) &&
                ReleaseTitleRules.IsEditionNamed(searchedGame.GameMetadata.Value.Title))
            {
                _logger.Debug("Matched release '{0}' to searched game '{1}' by exact title: {2} is the year of the original game the edition is based on", parsedGameInfo.PrimaryGameTitle, searchedGame.Title, parsedGameInfo.Year);

                return new FindGameResult(searchedGame, GameMatchType.Title);
            }

            // Same as in FindByTitleIncludingYear: the number the parser read
            // as the release year may be part of the searched game's own name
            // ("<Game> 2020", released 2019), and then the exact-title check
            // above fails on the title and the year gate rejects the year
            // (#209). Putting the number back on has to produce the game's WHOLE
            // clean title, so this is an exact match and not a loosening of the
            // prefix rule #206 tightened.
            var cleanTitlesIncludingYear = ReleaseTitleRules.TitlesIncludingYear(parsedGameInfo).Select(t => t.CleanGameTitle()).ToArray();

            if (possibleTitles.Any(pt => pt.IsNotNullOrWhiteSpace() && cleanTitlesIncludingYear.Contains(pt)))
            {
                _logger.Debug("Matched release '{0}' to searched game '{1}': {2} is part of the game's own title, not the release year", parsedGameInfo.PrimaryGameTitle, searchedGame.Title, parsedGameInfo.Year);

                return new FindGameResult(searchedGame, GameMatchType.Title);
            }

            // The searched game, in an edition: "<Game> Deluxe Edition" is the
            // game itself in a bigger box, and an edition nobody listed
            // ("<Game> Tarnished Edition") counts when the release's year says
            // it is this game's. The title less its edition has to equal the
            // searched game's WHOLE title, the year has to be one the game came
            // out in, and no other library game may match more of the release's
            // title - "<Game> Deluxe" is a game of its own, and a release named
            // after it belongs to it.
            var editionlessTitles = ReleaseTitleRules.TitlesWithoutEditionSuffix(parsedGameInfo)
                .Select(t => t.CleanGameTitle())
                .ToArray();

            var editionOfTitle = possibleTitles.FirstOrDefault(pt => pt.IsNotNullOrWhiteSpace() && editionlessTitles.Contains(pt));

            if (editionOfTitle != null &&
                (parsedGameInfo.Year < 1800 || searchedGame.GameMetadata.Value.HasReleaseYear(parsedGameInfo.Year)) &&
                !AnotherGameIsACloserTitleMatch(parsedGameInfo, searchedGame, editionOfTitle))
            {
                _logger.Debug("Matched release '{0}' to searched game '{1}': the release is an edition of it", parsedGameInfo.PrimaryGameTitle, searchedGame.Title);

                return new FindGameResult(searchedGame, GameMatchType.Title);
            }

            // DLC/update/season-pass titles embed the addon's own name
            // ("Hades The Blood Price"), so the exact-title check fails. For
            // base-requiring content, accept the searched game when its clean
            // title is a prefix of the release's clean title (#149) — same
            // fallback GetGame applies outside of search.
            //
            // The release's title has to continue into an add-on marker where
            // the searched game's title ends, and no other game in the library
            // may match more of that title: a search for "<Game>" returns the
            // releases of "<Game> <Word>" too, and those belong to that game
            // (#206).
            var addonOfTitle = parsedGameInfo.ContentType.RequiresBaseGame()
                ? possibleTitles.FirstOrDefault(pt => pt.IsNotNullOrWhiteSpace() && ReleaseTitleRules.IsAddonOfGameTitle(parsedGameInfo, pt))
                : null;

            if (addonOfTitle != null &&
                !AnotherGameIsACloserTitleMatch(parsedGameInfo, searchedGame, addonOfTitle))
            {
                _logger.Debug("Matched base-requiring release '{0}' to searched game '{1}' by title prefix", parsedGameInfo.PrimaryGameTitle, searchedGame.Title);
                return new FindGameResult(searchedGame, GameMatchType.Title);
            }

            // Fallback: check if ALL significant words from the game title appear in the release title.
            // This handles cases where DLC/expansion names are inside parentheses and stripped by the parser.
            // e.g. "Factorio (v2.0.7 + Space Age DLC) [FitGirl Repack]" should match "Factorio: Space Age"
            if (!titleMatched &&
                parsedGameInfo.ReleaseTitle.IsNotNullOrWhiteSpace() &&
                HasEveryTitleWord(parsedGameInfo, searchedGame) &&
                (parsedGameInfo.Year < 1800 || searchedGame.GameMetadata.Value.HasReleaseYear(parsedGameInfo.Year)))
            {
                _logger.Debug("Matched release '{0}' to searched game '{1}': every word of the game's title is in the release name", parsedGameInfo.PrimaryGameTitle, searchedGame.Title);

                return new FindGameResult(searchedGame, GameMatchType.Title);
            }

            return null;
        }

        // One entry out of several that share a title, by the release's platform,
        // or MultipleGamesFoundException like every other title lookup when the
        // platform does not settle it.
        private static Game PickForReleasePlatform(List<Game> games, PlatformFamily releasePlatform)
        {
            var game = GamePlatformMatcher.SelectForReleasePlatform(games, releasePlatform);

            if (game == null)
            {
                throw new MultipleGamesFoundException(games, "Expected one game, but found {0}. Matching games: {1}", games.Count, string.Join(",", games));
            }

            return game;
        }

        // Prefer the closest title match over a prefix match: when another game
        // in the library matches MORE of the release's title than the searched
        // game does — up to all of it — that game owns the release. "<Game>
        // <Word>" is its own IGDB entry, and a search for "<Game>" returns its
        // releases too (#206).
        private bool AnotherGameIsACloserTitleMatch(ParsedGameInfo parsedGameInfo, Game searchedGame, string matchedCleanTitle)
        {
            var allGames = _gameService.GetAllGames();

            if (allGames == null)
            {
                return false;
            }

            var cleanTitles = parsedGameInfo.GameTitles.Select(t => t.CleanGameTitle()).ToList();

            return allGames.Any(g => g.Id != searchedGame.Id &&
                                     g.GameMetadata.Value.CleanTitle.IsNotNullOrWhiteSpace() &&
                                     g.GameMetadata.Value.CleanTitle.Length > matchedCleanTitle.Length &&
                                     cleanTitles.Any(ct => ct.StartsWith(g.GameMetadata.Value.CleanTitle)));
        }

        // Whether every word of one of the game's titles is in the release name,
        // for a title the parser could not read.
        private bool HasEveryTitleWord(ParsedGameInfo parsedGameInfo, Game searchedGame)
        {
            var releaseWords = ReleaseTitleRules.FallbackReleaseWords(parsedGameInfo);

            var gameTitlesToCheck = new List<string> { searchedGame.GameMetadata.Value.Title };
            if (searchedGame.GameMetadata.Value.OriginalTitle.IsNotNullOrWhiteSpace())
            {
                gameTitlesToCheck.Add(searchedGame.GameMetadata.Value.OriginalTitle);
            }

            // The words the parser DID read as the release's title. The
            // fallback below is only for the words it could not see.
            var parsedTitleWords = ReleaseTitleRules.Words(string.Join(" ", parsedGameInfo.GameTitles)).ToHashSet();

            foreach (var title in gameTitlesToCheck)
            {
                // Keep digit-bearing words regardless of length: dropping the
                // "2" from "Half-Life 2" would make any Half-Life release
                // (Alyx, HL1) satisfy the all-words check and be grabbed as
                // the searched sequel.
                var titleWords = ReleaseTitleRules.Words(title)
                    .Where(w => w.Length >= 2 || w.Any(char.IsDigit))
                    .ToList();

                if (titleWords.Count >= 2 && titleWords.All(w => releaseWords.Contains(w)))
                {
                    // This fallback exists for a title the parser could not
                    // see at all, because it sat in parentheses: "Factorio
                    // (… + Space Age DLC)" for "Factorio: Space Age". When
                    // every word of the game's title is already in the
                    // title the parser DID read, the exact-title and
                    // prefix rules above have had their say — and a parsed
                    // title that adds a word on top of the game's title is
                    // a different game. Without this, every base release
                    // of "<Game> <Word>" matched a search for "<Game>" and
                    // was imported into its folder (#206).
                    if (titleWords.All(w => parsedTitleWords.Contains(w)))
                    {
                        continue;
                    }

                    // A sequel is a different game, whatever its words add
                    // up to (#211).
                    if (ReleaseTitleRules.IsDifferentSequel(parsedGameInfo, title))
                    {
                        _logger.Debug("Not matching release '{0}' to searched game '{1}': a different trailing number is a different game", parsedGameInfo.PrimaryGameTitle, searchedGame.Title);
                        continue;
                    }

                    return true;
                }
            }

            return false;
        }
    }
}
