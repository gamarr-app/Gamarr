using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// The other ways <see cref="Parser"/> reads a release name: with a tracker's
    /// decoration, a console dump's tags or an abbreviation's dots out of the
    /// way. Each parses a rewritten name, so what is read off the tokens that
    /// were cut away comes from the full release name again.
    /// </summary>
    internal static class ReleaseNameRetries
    {
        // A doubled dot between two words: an abbreviation's own dot plus the
        // separator of a dot-separated name ("Arena.Capt..E.Shadow").
        internal static readonly Regex DoubledSeparatorDotRegex = new Regex(@"(?<=[A-Za-z0-9])\.{2,}(?=[A-Za-z0-9])", RegexOptions.Compiled);

        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(ReleaseNameRetries));

        private static readonly Regex TitleWordRegex = new Regex(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

        private static readonly Regex ReleaseYearRegex = new Regex(@"\b(?:19|20)\d{2}\b", RegexOptions.Compiled);

        // The dot separators of such a name, so the whole name can be respaced:
        // a run of two or more dots keeps one (it is the abbreviation's), a single
        // dot is only a separator and becomes a space. Restricted to dots between
        // LETTERS so a version or build number ("v1.0.2") is left alone.
        private static readonly Regex LetterSeparatorDotRegex = new Regex(@"(?<=[A-Za-z])\.+(?=[A-Za-z])", RegexOptions.Compiled);

        // A tracker decorates a release name: "<release name> (2014) [Windows /
        // English / P2P]". Parse the release name on its own, then put back what
        // the decoration said.
        //
        // The year is the decoration's. The one exception is a release name that
        // read a year of its own and a different one: "Cyberpunk 2077 (2020)"
        // reads 2077 as the year, and cutting the decoration off cannot say
        // whether that number belongs to the title. Those are left to the shapes
        // that see the whole name (null here), which know the difference.
        internal static ParsedGameInfo ParseWithoutDecoration(string originalTitle, Func<string, ParsedGameInfo> parse)
        {
            var decoration = TrackerDecoration.Parse(originalTitle);

            if (decoration == null)
            {
                return null;
            }

            Logger.Debug("Parsing the release name without its tracker decoration: '{0}'", decoration.ReleaseName);

            var result = parse(decoration.ReleaseName);

            if (result == null)
            {
                return null;
            }

            if (decoration.Year > 0 && result.Year > 0 && result.Year != decoration.Year)
            {
                Logger.Debug("The release name '{0}' read {1} as its year, the decoration says {2}: leaving it to the shapes that see the whole name", decoration.ReleaseName, result.Year, decoration.Year);

                return null;
            }

            RestoreFullReleaseName(result, originalTitle);

            if (decoration.Year > 0)
            {
                result.Year = decoration.Year;
            }

            // The decoration carries the languages ("[Windows / English / P2P]").
            // Read them the way the main pass does: off the release name with
            // the game's own name and the group taken out, so a title word
            // ("The Italian Job") is not taken for a language.
            result.Languages = ParseReleaseLanguages(result.SimpleReleaseTitle, FileExtensions.RemoveFileExtension(originalTitle), result.ReleaseGroup);

            return result;
        }

        // A console release carries its region/platform tags between the
        // game name and the group ("Game.Name.EUR.NSW-GRP"). Those names
        // parse, so no retry after a failure ever fires for them - they just
        // parse with "EUR NSW" inside the game title, and then match no game
        // (#209). So this is attempted FIRST, and only for names that
        // actually carry such a tag; everything else is untouched. If the
        // stripped name parses to nothing the full name is parsed afterwards
        // exactly as before, which is what keeps this from regressing a
        // name that already worked.
        //
        // The same goes for the platform a name says it is for, after the
        // game ("Metroid Dread - Nintendo Switch"): it parses too, with the
        // phrase left in the title.
        internal static ParsedGameInfo ParseWithoutTrailingMetadata(string originalTitle, Func<string, ParsedGameInfo> parse)
        {
            var regionTitle = ConsoleTitleParser.RemoveRegionMetadata(originalTitle) ?? ConsoleTitleParser.RemoveTrailingTags(originalTitle);

            if (regionTitle == null)
            {
                return null;
            }

            Logger.Debug("Retrying without the trailing release metadata: '{0}'", regionTitle);

            var result = parse(regionTitle);

            if (result == null)
            {
                return null;
            }

            // Only the title was rewritten; the tokens carrying the
            // quality, version, content type, platform and group all
            // live in the part that was removed, so they are read off
            // the full release name.
            RestoreFullReleaseName(result, originalTitle);

            if (result.ReleaseGroup.IsNullOrWhiteSpace())
            {
                result.ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(originalTitle);
            }

            result.Languages = ParseReleaseLanguages(result.SimpleReleaseTitle, FileExtensions.RemoveFileExtension(originalTitle), result.ReleaseGroup);

            return result;
        }

        // Console dumps are made almost entirely of tokens the title regexes do
        // not recognise, so they match nothing and fail. Strip the decorations
        // and try once more. This runs only after a failure, so it cannot
        // change any name that already parses. parse is told whether the name
        // it gets has been through ConsoleTitleParser.
        internal static ParsedGameInfo ParseAsConsoleRelease(string originalTitle, Func<string, bool, ParsedGameInfo> parse)
        {
            var consoleTitle = ConsoleTitleParser.Normalize(originalTitle);

            if (consoleTitle != null)
            {
                Logger.Debug("Retrying as a console release: '{0}'", consoleTitle);

                var consoleResult = parse(consoleTitle, true);

                if (consoleResult != null)
                {
                    // The name was cleaned only so the title regexes could
                    // read it. Everything else still comes off the full
                    // release name, which is where the tokens carrying the
                    // quality, version, content type and platform live.
                    RestoreFullReleaseName(consoleResult, originalTitle);

                    return consoleResult;
                }
            }

            // A dot-separated name whose words include an abbreviation reads
            // as "Arena.Capt..E.Shadow": the abbreviation's dot and the
            // separator sit side by side. No release-shape regex recognises
            // the name (its group is not one we know), and the bare fallback
            // only reads spaced words, so the console retry hands back a name
            // that is still fully dotted and fails again. Respace it and try
            // once more, keeping the abbreviation's dot.
            // Gated on the doubled dot: an ordinary dot-separated name says
            // nothing about where its words end, and rewriting those has
            // never been this parser's job. This runs only after both earlier
            // attempts have failed, so it cannot change a name that parses.
            var abbreviationTitle = NormalizeAbbreviationDots(consoleTitle ?? originalTitle);

            if (abbreviationTitle == null)
            {
                return null;
            }

            Logger.Debug("Retrying with the abbreviation dot separated: '{0}'", abbreviationTitle);

            // The permissive word class is offered here only when the
            // name went through ConsoleTitleParser first. With
            // consoleTitle null nothing was stripped, so an all-caps
            // scene tag the normaliser does not touch (".INTERNAL",
            // ".READNFO") would still be sitting in the name and could
            // land inside the parsed title.
            var abbreviationResult = parse(abbreviationTitle, consoleTitle != null);

            if (abbreviationResult != null)
            {
                // Same reasoning as the console retry above: only the
                // title was rewritten, everything else still comes off
                // the full release name.
                RestoreFullReleaseName(abbreviationResult, originalTitle);
            }

            return abbreviationResult;
        }

        // A name nothing else reads because of the list of what it comes with
        // ("Game incl DLC + Language Pack PS5 pkg"): read the name in front of
        // the list. The last attempt, so it cannot change a name that parses.
        // A year said after the list still says which game it is, so it goes
        // with the name.
        internal static ParsedGameInfo ParseWithoutContentList(string originalTitle, Func<string, ParsedGameInfo> parse)
        {
            var name = ReleaseContentTags.Cut(originalTitle);

            if (name == originalTitle)
            {
                return null;
            }

            var year = ReleaseYearRegex.Match(originalTitle, name.Length);

            if (year.Success)
            {
                name = $"{name} ({year.Value})";
            }

            Logger.Debug("Retrying without the list of included content: '{0}'", name);

            var result = parse(name);

            if (result == null)
            {
                return null;
            }

            RestoreFullReleaseName(result, originalTitle);

            if (result.ReleaseGroup.IsNullOrWhiteSpace())
            {
                result.ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(originalTitle);
            }

            result.Languages = ParseReleaseLanguages(result.SimpleReleaseTitle, FileExtensions.RemoveFileExtension(originalTitle), result.ReleaseGroup);

            return result;
        }

        // The languages a release name states. Every way of reading a name ends here, so
        // a release gets the same languages whichever shape parsed it.
        //
        // The title is read from simpleReleaseTitle (the game's own title replaced by "A
        // Game") and the release group is masked, to avoid false positives from language
        // words in titles and group names (e.g. "The Italian Job"). Hebrew (HebDubbed) and
        // Ukrainian (UKR) use markers unlikely to be in game titles, and a shape that cut
        // the name apart may have dropped them from simpleReleaseTitle, so those two are
        // also read from the full release name.
        internal static List<Language> ParseReleaseLanguages(string simpleReleaseTitle, string releaseTitle, string releaseGroup)
        {
            var langTitle = releaseGroup.IsNotNullOrWhiteSpace() ? simpleReleaseTitle.Replace(releaseGroup, "RlsGrp") : simpleReleaseTitle;
            var languages = LanguageParser.ParseLanguages(langTitle);

            var fullTitle = releaseGroup.IsNotNullOrWhiteSpace() ? releaseTitle.Replace(releaseGroup, "RlsGrp") : releaseTitle;
            var specificLanguages = LanguageParser.ParseLanguages(fullTitle)
                .Where(l => l == Language.Hebrew || l == Language.Ukrainian)
                .ToList();

            if (!specificLanguages.Any())
            {
                return languages;
            }

            // If the result is just Unknown, replace it with the specific languages;
            // otherwise add any that are missing.
            if (languages.Count == 1 && languages[0] == Language.Unknown)
            {
                return specificLanguages;
            }

            foreach (var language in specificLanguages)
            {
                if (!languages.Contains(language))
                {
                    languages.Add(language);
                }
            }

            return languages;
        }

        // The retries parse a rewritten name, so everything that is read off the
        // tokens they cut away has to come from the full release name instead -
        // quality, version, content type, platform, and the text custom formats
        // match. Every retry ends here, so a field added to ParsedGameInfo is
        // restored once and not in four copies.
        private static void RestoreFullReleaseName(ParsedGameInfo result, string originalTitle)
        {
            result.Quality = QualityParser.ParseQuality(originalTitle);
            result.GameVersion = GameVersionParser.Parse(originalTitle);
            result.ContentType = ContentTypeParser.ParseContentType(originalTitle);
            result.Platform = PlatformParser.ParsePlatform(originalTitle);
            result.PlatformString = PlatformParser.ParsePlatformString(originalTitle);
            result.OriginalTitle = originalTitle;
            result.ReleaseTitle = originalTitle;
            result.SimpleReleaseTitle = ReplaceGameTitle(originalTitle, result.PrimaryGameTitle);
            RestoreEditionAndIgdbId(result);
        }

        // The retries parse a rewritten name, so the edition and igdb id that
        // sit in the part they cut away would otherwise be lost. An edition the
        // title regex itself captured is kept.
        private static void RestoreEditionAndIgdbId(ParsedGameInfo result)
        {
            if (result.Edition.IsNullOrWhiteSpace())
            {
                result.Edition = Parser.ParseEdition(result.SimpleReleaseTitle);
            }

            if (result.IgdbId == 0)
            {
                result.IgdbId = Parser.ParseIgdbId(result.SimpleReleaseTitle);
            }
        }

        /// <summary>
        /// The full release name with the game's own name replaced, which is what
        /// custom formats and language detection read. Used after a retry, where
        /// the title was parsed from a rewritten name and its offsets and
        /// separators no longer line up with the original, so the title is found
        /// by its words instead. If it isn't there, the name is kept whole: a
        /// format can then still match every token the release carries.
        /// </summary>
        private static string ReplaceGameTitle(string releaseName, string gameTitle)
        {
            var simpleReleaseTitle = FileExtensions.RemoveFileExtension(releaseName).SimplifyReleaseTitle();
            var words = TitleWordRegex.Matches(gameTitle ?? string.Empty).Select(m => m.Value).ToList();

            if (words.Count == 0)
            {
                return simpleReleaseTitle;
            }

            // Words are letters and digits only, so none of them needs escaping.
            var titlePattern = string.Join(@"[^\p{L}\p{N}]+", words);
            var titleRegex = new Regex(@"(?<![\p{L}\p{N}])" + titlePattern + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase);

            return titleRegex.Replace(simpleReleaseTitle, m => m.Value.Contains('.') ? "A.Game" : "A Game", 1);
        }

        /// <summary>
        /// Respace a dot-separated name that carries an abbreviation dot, or null
        /// if it carries none.
        /// </summary>
        private static string NormalizeAbbreviationDots(string title)
        {
            if (title.IsNullOrWhiteSpace() || !DoubledSeparatorDotRegex.IsMatch(title))
            {
                return null;
            }

            var normalized = LetterSeparatorDotRegex.Replace(title, m => m.Length > 1 ? ". " : " ");

            normalized = Regex.Replace(normalized, @"\s{2,}", " ").Trim();

            return normalized == title ? null : normalized;
        }
    }
}
