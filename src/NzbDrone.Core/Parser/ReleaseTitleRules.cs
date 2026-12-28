using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// How a release's title compares with a game's: the titles a parse can stand
    /// for, and when a title reads as an add-on, an edition or a sequel. Nothing
    /// here reads the library.
    /// </summary>
    internal static class ReleaseTitleRules
    {
        // The segments the parser cut away because they sat in brackets, which
        // is the only place the all-words fallback is allowed to look for the
        // words it could not read (#211).
        private static readonly Regex BracketedSegmentRegex = new Regex(@"[(\[{]([^)\]}]*)[)\]}]", RegexOptions.Compiled);

        // Version numbers carry digits that are not part of any title: "Update
        // v11.2.0" must not supply the "2" of a sequel's name (#211).
        private static readonly Regex VersionTokenRegex = new Regex(@"\bv?\d+(?:\.\d+)+\b", RegexOptions.Compiled);

        // "<Game>: Nintendo Switch 2 Edition". A release on Switch 2 is already
        // placed there by its platform tag and does not repeat the suffix (#288).
        private static readonly Regex Switch2EditionSuffixRegex = new Regex(
            @"[\s:\u2013\u2014-]*\(?\s*(?:Nintendo\s+)?Switch(?:\s|\u2122|\u00AE)*2\s+Edition\s*\)?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // A game title that names an edition rather than only a product: "Final
        // Cut", "Definitive Edition", "Remastered", "GOTY". Only whole phrases,
        // so an ordinary title word ("Special Forces", "Gold Rush") is not one.
        private static readonly Regex EditionNamedTitleRegex = new Regex(
            @"\b(?:(?:Final|Director'?s|Extended|Definitive|Complete|Ultimate|Deluxe|Enhanced|Special|Anniversary|Collector'?s|Legendary|Premium|Gold|GOTY|Game\s+of\s+the\s+Year)\s+(?:Cut|Edition|Version)|Remaster(?:ed)?|GOTY|Game\s+of\s+the\s+Year)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // "<Game> Deluxe Edition", "<Game> Tarnished Edition": a release that
        // names the game and then an edition of it. "known" is the vocabulary
        // of editions that are the same game in a bigger box; any other single
        // word in front of "Edition" is an edition too, but not one that is
        // known to be the same game (a "Definitive Edition" or an "Anniversary
        // Edition" is often a remaster with an IGDB entry of its own). "Special",
        // "Enhanced" and the remaster-branded words are left out of the
        // vocabulary for that reason. One word only, so a longer name in front
        // of "Edition" is read as part of the game's title and not as an edition
        // of the shorter one. A one-word edition that is not in the vocabulary
        // still has to be vouched for by the release's year (see
        // TitlesWithoutEditionSuffix), which is what keeps a release of
        // "Elden Ring Nightreign" (2025) from being an edition of "Elden Ring"
        // (2022).
        private static readonly Regex TrailingEditionRegex = new Regex(
            @"^(?<game>.*?\S)[\s:\u2013\u2014-]+(?:(?<known>Standard|Deluxe|Digital\s+Deluxe|Premium|Ultimate|Gold|Complete|Collector[\u2019']?s|Limited|GOTY|Game\s+of\s+the\s+Year)|\p{L}[\p{L}\p{N}\u2019']*)\s+Edition$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TrailingNumberRegex = new Regex(@"\d+$", RegexOptions.Compiled);

        private static readonly Regex WordSplitRegex = new Regex(@"[^a-z0-9]+", RegexOptions.Compiled);

        // The Switch 2 edition of a game is named "<Game>: Nintendo Switch 2
        // Edition", which a release on Switch 2 does not repeat. For a
        // release whose OWN platform is Switch 2 the shorter name is the
        // same game; an original Switch release never gets it, so it cannot
        // be taken for the Switch 2 edition, and a different title (a
        // sequel) still has to equal the shorter name exactly.
        internal static IEnumerable<string> Switch2EditionTitles(ParsedGameInfo parsedGameInfo, Game searchedGame)
        {
            if (parsedGameInfo.Platform != PlatformFamily.NintendoSwitch2 ||
                (searchedGame.Platform != PlatformFamily.NintendoSwitch2 && searchedGame.Platform != PlatformFamily.Unknown))
            {
                return Enumerable.Empty<string>();
            }

            var metadata = searchedGame.GameMetadata.Value;

            return new[] { metadata.Title, metadata.OriginalTitle }
                .Where(title => title.IsNotNullOrWhiteSpace() && Switch2EditionSuffixRegex.IsMatch(title))
                .Select(title => Switch2EditionSuffixRegex.Replace(title, string.Empty).CleanGameTitle())
                .Where(title => title.IsNotNullOrWhiteSpace());
        }

        // A title that names an edition rather than only a product.
        internal static bool IsEditionNamed(string title)
        {
            return EditionNamedTitleRegex.IsMatch(title ?? string.Empty);
        }

        // The words of a text, as the all-words fallback compares them.
        internal static IEnumerable<string> Words(string text)
        {
            return WordSplitRegex.Split(text.ToLowerInvariant()).Where(w => w.Length > 0);
        }

        // The parsed titles with the year put back on the end, for a game whose
        // own name ends in a year-like number (#209). Empty when the parse read
        // no year, so every caller can use it unconditionally.
        internal static List<string> TitlesIncludingYear(ParsedGameInfo parsedGameInfo)
        {
            if (parsedGameInfo.Year < 1800)
            {
                return new List<string>();
            }

            return parsedGameInfo.GameTitles
                .Where(t => t.IsNotNullOrWhiteSpace())
                .Select(t => $"{t} {parsedGameInfo.Year}")
                .ToList();
        }

        // The parsed titles with the edition the parser cut out put back on the
        // end. Empty when the parse read no edition.
        internal static List<string> TitlesIncludingEdition(ParsedGameInfo parsedGameInfo)
        {
            if (parsedGameInfo.Edition.IsNullOrWhiteSpace())
            {
                return new List<string>();
            }

            return parsedGameInfo.GameTitles
                .Where(t => t.IsNotNullOrWhiteSpace())
                .Select(t => $"{t} {parsedGameInfo.Edition}")
                .ToList();
        }

        // The parsed titles with a trailing "<Edition> Edition" taken off, for the
        // game the release is an edition OF: "Elden Ring Deluxe Edition" is Elden
        // Ring. Empty when no title ends that way, so every caller can use it
        // unconditionally.
        //
        // Two tiers, because over-matching a release is worse than missing it:
        //
        //  * An edition from the vocabulary of additive ones ("Deluxe",
        //    "Premium", "Game of the Year", ...) is the same game with or without
        //    a year - the caller's year check still applies when there is one.
        //  * Any other "<Word> Edition" ("Tarnished Edition") only counts when
        //    the release carries a year, because the caller then requires the
        //    game to have come out in that year. A release with no year and an
        //    edition name nobody listed is left unmatched.
        //
        // Add-on releases are left to the add-on rules, which know their own
        // markers ("<Game> Deluxe Edition Update v1.2").
        internal static List<string> TitlesWithoutEditionSuffix(ParsedGameInfo parsedGameInfo)
        {
            var titles = new List<string>();

            if (parsedGameInfo.ContentType.RequiresBaseGame())
            {
                return titles;
            }

            foreach (var title in parsedGameInfo.GameTitles.Where(t => t.IsNotNullOrWhiteSpace()))
            {
                var match = TrailingEditionRegex.Match(title.Trim());

                if (match.Success && (match.Groups["known"].Success || parsedGameInfo.Year >= 1800))
                {
                    titles.Add(match.Groups["game"].Value);
                }
            }

            return titles;
        }

        /// <summary>
        /// What is left of <paramref name="title"/> once <paramref name="cleanGameTitle"/>
        /// has been consumed off the front, or null when the game's title is not
        /// a WHOLE-WORD prefix of it.
        /// </summary>
        /// <remarks>
        /// Each candidate prefix is cleaned as a whole rather than word by word,
        /// because <see cref="Parser.CleanGameTitle"/> drops articles ("of", "the") and
        /// so is not distributive over words.
        ///
        /// Shared by IsAddonOfGameTitle (which asks whether a release reads as an
        /// add-on OF a game) and GameComponentMatcher (which asks which DLC slot
        /// of that game the add-on is), so the two agree on where a game's title
        /// ends and the add-on's own name begins (#212).
        /// </remarks>
        internal static string GetTitleRemainder(string title, string cleanGameTitle)
        {
            if (title.IsNullOrWhiteSpace() || cleanGameTitle.IsNullOrWhiteSpace())
            {
                return null;
            }

            var words = title.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            for (var i = 1; i <= words.Length; i++)
            {
                if (string.Join(" ", words.Take(i)).CleanGameTitle() == cleanGameTitle)
                {
                    return string.Join(" ", words.Skip(i));
                }
            }

            return null;
        }

        // True when the release's title reads as an add-on OF this game: the
        // game's title, then an add-on marker ("<Game> Update v1.2", "<Game>
        // DLC <name>", "<Game> Wave 1 DLC").
        //
        // An extra word that is not a marker is what #206 was about: "<Game>
        // <Word>" is a separate IGDB entry, and its base release and 17 of its
        // updates were matched to "<Game>" and imported into its folder. A DLC
        // release is still allowed to lead with the DLC's own name, since that
        // is how DLC releases are named ("Hades The Blood Price DLC") and the
        // marker then sits at the end — an UPDATE gets no such latitude, as
        // "<Game> <Word> Update v2.3.0" is an update of "<Game> <Word>".
        internal static bool IsAddonOfGameTitle(ParsedGameInfo parsedGameInfo, string cleanGameTitle)
        {
            return parsedGameInfo.GameTitles.Any(releaseTitle =>
            {
                var remainder = GetTitleRemainder(releaseTitle, cleanGameTitle);

                if (remainder == null)
                {
                    return false;
                }

                if (remainder.IsNullOrWhiteSpace() || ContentTypeParser.StartsWithAddonMarker(remainder))
                {
                    return true;
                }

                return parsedGameInfo.ContentType.IncludesDlc() &&
                       !parsedGameInfo.ContentType.IncludesBaseGame() &&
                       ContentTypeParser.ParseContentType(remainder).IncludesDlc();
            });
        }

        // The words the all-words fallback may read: the title the parser DID
        // read, plus the bracketed segments it cut away — and nothing else.
        //
        // It used to split the WHOLE release name, so every version number,
        // group tag and platform token was offered up as a title word. That is
        // how "Aaaaaaaa 3 Update v11.2.0 NSW-GRP" matched a search for
        // "Aaaaaaaa 2": the "2" of the sequel's name came out of "v11.2.0"
        // (#211). The fallback exists for a title the parser could not see
        // because it sat in parentheses ("Factorio (… + Space Age DLC)" for
        // "Factorio: Space Age"), so the brackets are the only place it needs
        // to look, and dotted version numbers are dropped even from those.
        internal static HashSet<string> FallbackReleaseWords(ParsedGameInfo parsedGameInfo)
        {
            var sources = new List<string>(parsedGameInfo.GameTitles.Where(t => t.IsNotNullOrWhiteSpace()));

            foreach (Match segment in BracketedSegmentRegex.Matches(parsedGameInfo.ReleaseTitle ?? string.Empty))
            {
                sources.Add(segment.Groups[1].Value);
            }

            return Words(VersionTokenRegex.Replace(string.Join(" ", sources).ToLowerInvariant(), " ")).ToHashSet();
        }

        // True when the release's title and the game's title are the same name
        // with a DIFFERENT trailing number: "<Game> 3" is not "<Game> 2", it is
        // its own IGDB entry and usually not even in the library (#211). The
        // stems have to be identical, so a DLC release whose name happens to end
        // in a number ("<Game> 8 Booster Course Pass Wave 1") is untouched.
        internal static bool IsDifferentSequel(ParsedGameInfo parsedGameInfo, string gameTitle)
        {
            var cleanGameTitle = gameTitle.CleanGameTitle();

            if (cleanGameTitle.IsNullOrWhiteSpace())
            {
                return false;
            }

            var gameNumber = TrailingNumberRegex.Match(cleanGameTitle);

            if (!gameNumber.Success)
            {
                return false;
            }

            var gameStem = cleanGameTitle.Substring(0, gameNumber.Index);

            var cleanReleaseTitles = parsedGameInfo.GameTitles
                .Where(t => t.IsNotNullOrWhiteSpace())
                .Select(t => t.CleanGameTitle())
                .ToList();

            if (cleanReleaseTitles.Count == 0)
            {
                return false;
            }

            return cleanReleaseTitles.All(t =>
            {
                var releaseNumber = TrailingNumberRegex.Match(t);

                return releaseNumber.Success &&
                       releaseNumber.Value != gameNumber.Value &&
                       t.Substring(0, releaseNumber.Index) == gameStem;
            });
        }
    }
}
