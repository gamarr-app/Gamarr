using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    public static class Parser
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(Parser));

        private static readonly Regex EditionRegex = new Regex(@"\(?\b(?<edition>(((Recut.|Extended.|Ultimate.)?(Director.?s|Collector.?s|Theatrical|Ultimate|Extended|Despecialized|(Special|Rouge|Final|Assembly|Imperial|Diamond|Signature|Hunter|Rekall)(?=(.(Cut|Edition|Version)))|\d{2,3}(th)?.Anniversary)(?:.(Cut|Edition|Version))?(.(Extended|Uncensored|Remastered|Unrated|Uncut|Open.?Matte|IMAX|Fan.?Edit))?|((Uncensored|Remastered|Unrated|Uncut|Open?.Matte|IMAX|Fan.?Edit|Restored|((2|3|4)in1))))))\b\)?", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Note: Using EditionRegex directly instead of ^.+? prefix to avoid catastrophic backtracking
        // The old pattern (^.+? + EditionRegex) caused O(n²) or worse performance as the regex engine
        // tried every possible split point in the string when the edition pattern didn't match early.

        private static readonly Regex[] ReportGameTitleRegex = new[]
        {
            // Anime [Subgroup] and Year
            new Regex(@"^(?:\[(?<subgroup>.+?)\][-_. ]?)(?<title>(?![(\[]).+?)?(?:(?:[-_\W](?<![)\[!]))*(?<year>(1(8|9)|20)\d{2}(?!p|i|x|\d+|\]|\W\d+)))+.*?(?<hash>\[\w{8}\])?(?:$|\.)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Anime [Subgroup] no year, versioned title, hash
            new Regex(@"^(?:\[(?<subgroup>.+?)\][-_. ]?)(?<title>(?![(\[]).+?)((v)(?:\d{1,2})(?:([-_. ])))(\[.*)?(?:[\[(][^])])?.*?(?<hash>\[\w{8}\])(?:$|\.)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Anime [Subgroup] no year, info in double sets of brackets, hash
            new Regex(@"^(?:\[(?<subgroup>.+?)\][-_. ]?)(?<title>(?![(\[]).+?)(\[.*).*?(?<hash>\[\w{8}\])(?:$|\.)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Anime [Subgroup] no year, info in parentheses or brackets, hash
            new Regex(@"^(?:\[(?<subgroup>.+?)\][-_. ]?)(?<title>(?![(\[]).+)(?:[\[(][^])]).*?(?<hash>\[\w{8}\])(?:$|\.)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Some german or french tracker formats (missing year, ...) (Only applies to german and TrueFrench releases) - see ParserFixture for examples and tests - french removed as it broke all games w/ french titles
            new Regex(@"^(?<title>(?![(\[]).+?)((\W|_))(" + EditionRegex + @".{1,3})?(?:(?<!(19|20)\d{2}.*?)(?<!(?:Good|The)[_ .-])(German|TrueFrench))(.+?)(?=((19|20)\d{2}|$))(?<year>(19|20)\d{2}(?!p|i|\d+|\]|\W\d+))?(\W+|_|$)(?!\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Special, Despecialized, etc. Edition Games, e.g: Mission.Impossible.3.Special.Edition.2011
            new Regex(@"^(?<title>(?![(\[]).+?)?(?:(?:[-_\W](?<![)\[!]))*" + EditionRegex + @".{1,3}(?<year>(1(8|9)|20)\d{2}(?!p|i|\d+|\]|\W\d+)))+(\W+|_|$)(?!\\)",
                          RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Special, Despecialized, etc. Edition Games, e.g: Mission.Impossible.3.2011.Special.Edition //TODO: Seems to slow down parsing heavily!
            /*new Regex(@"^(?<title>(?![(\[]).+?)?(?:(?:[-_\W](?<![)\[!]))*(?<year>(19|20)\d{2}(?!p|i|(19|20)\d{2}|\]|\W(19|20)\d{2})))+(\W+|_|$)(?!\\)\(?(?<edition>(((Extended.|Ultimate.)?(Director.?s|Collector.?s|Theatrical|Ultimate|Final(?=(.(Cut|Edition|Version)))|Extended|Rogue|Special|Despecialized|\d{2,3}(th)?.Anniversary)(.(Cut|Edition|Version))?(.(Extended|Uncensored|Remastered|Unrated|Uncut|IMAX|Fan.?Edit))?|((Uncensored|Remastered|Unrated|Uncut|IMAX|Fan.?Edit|Edition|Restored|((2|3|4)in1))))))\)?",
                          RegexOptions.IgnoreCase | RegexOptions.Compiled),*/

            // Normal game format, e.g: Mission.Impossible.3.2011
            new Regex(@"^(?<title>(?![(\[]).+?)?(?:(?:[-_\W](?<![)\[!]))*(?<year>(1(8|9)|20)\d{2}(?!p|i|(1(8|9)|20)\d{2}|\]|\W+(1(8|9)|20)\d{2})))+(\W+|_|$)(?!\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // PassThePopcorn Torrent names: Star.Wars[PassThePopcorn]
            new Regex(@"^(?<title>.+?)?(?:(?:[-_\W](?<![()\[!]))*(?<year>(\[\w *\])))+(\W+|_|$)(?!\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // That did not work? Maybe some tool uses [] for years. Who would do that?
            new Regex(@"^(?<title>(?![(\[]).+?)?(?:(?:[-_\W](?<![)!]))*(?<year>(1(8|9)|20)\d{2}(?!p|i|\d+|\W\d+)))+(\W+|_|$)(?!\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // As a last resort for games that have ( or [ in their title.
            new Regex(@"^(?<title>.+?)?(?:(?:[-_\W](?<![)\[!]))*(?<year>(1(8|9)|20)\d{2}(?!p|i|\d+|\]|\W\d+)))+(\W+|_|$)(?!\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled)
        };

        private static readonly Regex[] ReportGameTitleFolderRegex = new[]
        {
            // When year comes first.
            new Regex(@"^(?:(?:[-_\W](?<![)!]))*(?<year>(19|20)\d{2}(?!p|i|\d+|\W\d+)))+(\W+|_|$)(?<title>.+?)?$")
        };

        private static readonly Regex[] RejectHashedReleasesRegex = new Regex[]
            {
                // Generic match for md5 and mixed-case hashes.
                new Regex(@"^[0-9a-zA-Z]{32}", RegexOptions.Compiled),

                // Generic match for shorter lower-case hashes.
                new Regex(@"^[a-z0-9]{24}$", RegexOptions.Compiled),

                // Format seen on some NZBGeek releases
                // Be very strict with these coz they are very close to the valid 101 ep numbering.
                new Regex(@"^[A-Z]{11}\d{3}$", RegexOptions.Compiled),
                new Regex(@"^[a-z]{12}\d{3}$", RegexOptions.Compiled),

                // Backup filename (Unknown origins)
                new Regex(@"^Backup_\d{5,}S\d{2}-\d{2}$", RegexOptions.Compiled),

                // 123 - Started appearing December 2014
                new Regex(@"^123$", RegexOptions.Compiled),

                // abc - Started appearing January 2015
                new Regex(@"^abc$", RegexOptions.Compiled | RegexOptions.IgnoreCase),

                // abc - Started appearing 2020
                new Regex(@"^abc[-_. ]xyz", RegexOptions.Compiled | RegexOptions.IgnoreCase),

                // b00bs - Started appearing January 2015
                new Regex(@"^b00bs$", RegexOptions.Compiled | RegexOptions.IgnoreCase)
            };

        // Regex to detect whether the title was reversed.
        private static readonly Regex ReversedTitleRegex = new Regex(@"(?:^|[-._ ])(p027|p0801)[-._ ]", RegexOptions.Compiled);

        // Regex to split game titles that contain `AKA`.
        private static readonly Regex AlternativeTitleRegex = new Regex(@"[ ]+(?:AKA|\/)[ ]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Regex to unbracket alternative titles.
        private static readonly Regex BracketedAlternativeTitleRegex = new Regex(@"(.*) \([ ]*AKA[ ]+(.*)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex NormalizeAlternativeTitleRegex = new Regex(@"[ ]+(?:A\.K\.A\.)[ ]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Articles are kept next to a single-LETTER word (acronyms such as "N.K.L.E"), not next to a
        // lone digit: "Game 3: The Sequel" and "Game 3 The Sequel" must clean the same.
        private static readonly Regex NormalizeRegex = new Regex(@"((?:\b|_)(?<!^|[^a-zA-Z0-9_'][a-zA-Z][^a-zA-Z0-9_'])([aà](?!$|[^a-zA-Z0-9_'][a-zA-Z][^a-zA-Z0-9_'])|an|the|and|or|of)(?!$)(?:\b|_))|\W|_",
                                                                RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Separators (anything but word chars and apostrophes, plus underscores) collapse to a
        // single space before NormalizeRegex runs, so its single-character-word exception sees
        // "3: The" and "3 The" identically.
        private static readonly Regex CleanTitleSeparatorRegex = new Regex(@"[^\w']+|_+", RegexOptions.Compiled);

        private static readonly Regex ReportIgdbId = new Regex(@"igdb(id)?-(?<igdbid>\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly RegexReplace SimpleTitleRegex = new RegexReplace(@"(?:(480|540|576|720|1080|2160)[ip]|[xh][\W_]?26[45]|DD\W?5\W1|[<>?*]|848x480|1280x720|1920x1080|3840x2160|4096x2160|(8|10)b(it)?|10-bit)\s*?(?![a-b0-9])",
                                                                string.Empty,
                                                                RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SimpleReleaseTitleRegex = new Regex(@"\s*(?:[<>?*|])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Valid TLDs http://data.iana.org/TLD/tlds-alpha-by-domain.txt

        private static readonly Regex CleanQualityBracketsRegex = new Regex(@"\[[a-z0-9 ._-]+\]$",
                                                                   RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex YearInTitleRegex = new Regex(@"^(?<title>.+?)(?:\W|_.)?[\(\[]?(?<year>\d{4})[\]\)]?",
                                                                RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SpecialCharRegex = new Regex(@"(\&|\:|\\|\/)+", RegexOptions.Compiled);
        private static readonly Regex PunctuationRegex = new Regex(@"[^\w\s]", RegexOptions.Compiled);
        private static readonly Regex ArticleWordRegex = new Regex(@"^(a|an|the)\s", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SpecialEpisodeWordRegex = new Regex(@"\b(part|special|edition|christmas)\b\s?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex DuplicateSpacesRegex = new Regex(@"\s{2,}", RegexOptions.Compiled);

        private static readonly Regex RequestInfoRegex = new Regex(@"^(?:\[.+?\])+", RegexOptions.Compiled);

        private static readonly string[] Numbers = new[] { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine" };

        private static readonly Regex MultiRegex = new (@"[_. ](?<multi>multi)[_. ]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex WhitespaceRegex = new Regex(@"\s", RegexOptions.Compiled);

        private static Dictionary<string, string> _umlautMappings = new Dictionary<string, string>
        {
            { "ö", "oe" },
            { "ä", "ae" },
            { "ü", "ue" },
        };

        public static ParsedGameInfo ParseGamePath(string path)
        {
            var fileInfo = new FileInfo(path);

            var result = ParseGameTitle(fileInfo.Name, true);

            if (result == null)
            {
                Logger.Debug("Attempting to parse game info using directory and file names. {0}", fileInfo.Directory.Name);
                result = ParseGameTitle(fileInfo.Directory.Name + " " + fileInfo.Name);
            }

            if (result == null)
            {
                Logger.Debug("Attempting to parse game info using directory name. {0}", fileInfo.Directory.Name);
                result = ParseGameTitle(fileInfo.Directory.Name + fileInfo.Extension);
            }

            return result;
        }

        public static ParsedGameInfo ParseGameTitle(string title, bool isDir = false)
        {
            var result = ParseGameTitle(title, isDir, true, true, false, true);

            TrackerDecoration.FillPlatform(result, title);

            return result;
        }

        // titleWasNormalized is true when "title" is not the release name but the
        // output of ConsoleTitleParser.Normalize / RemoveRegionMetadata, i.e. the
        // dump, platform, region and group tokens have already been taken off
        // it. Only then may the permissive bare-title shapes run (#222). It is
        // deliberately NOT inferred from allowConsoleRetry: the retries pass that
        // as false and the first raw pass passes it as true, so the two flags
        // mean opposite things.
        //
        // allowDecorationRetry is only true on the first, public call: it is the
        // step that cuts a tracker's "(year) [Platform / ...]" off the name and
        // parses what is left through this very method, which must not cut it a
        // second time.
        private static ParsedGameInfo ParseGameTitle(string title, bool isDir, bool allowConsoleRetry, bool allowRegionRetry = false, bool titleWasNormalized = false, bool allowDecorationRetry = false)
        {
            var originalTitle = title;

            // A tracker indexer appends "(year) [Platform / Languages / Type]" to
            // the release name. The shapes below were written for the name in
            // front of it, so that is what they get, FIRST; a decorated name
            // that does not parse that way falls through to the shapes that read
            // the decoration themselves, exactly as before.
            if (allowDecorationRetry)
            {
                var decoratedResult = ReleaseNameRetries.ParseWithoutDecoration(title, name => ParseGameTitle(name, isDir, allowConsoleRetry, allowRegionRetry));

                if (decoratedResult != null)
                {
                    return decoratedResult;
                }
            }

            if (allowRegionRetry)
            {
                var regionResult = ReleaseNameRetries.ParseWithoutTrailingMetadata(title, name => ParseGameTitle(name, isDir, true, false, true));

                if (regionResult != null)
                {
                    return regionResult;
                }
            }

            try
            {
                if (!ValidateBeforeParsing(title))
                {
                    return null;
                }

                Logger.Debug("Parsing string '{0}'", title);

                if (ReversedTitleRegex.IsMatch(title))
                {
                    var titleWithoutExtension = FileExtensions.RemoveFileExtension(title).ToCharArray();
                    Array.Reverse(titleWithoutExtension);

                    title = $"{new string(titleWithoutExtension)}{title.Substring(titleWithoutExtension.Length)}";

                    Logger.Debug("Reversed name detected. Converted to '{0}'", title);
                }

                var releaseTitle = FileExtensions.RemoveFileExtension(title);

                // Trim dashes from end
                releaseTitle = releaseTitle.Trim('-', '_');

                releaseTitle = releaseTitle.Replace("【", "[").Replace("】", "]");

                // Some trackers hand titles over HTML-escaped: "Pok&eacute;mon
                // Legends" and "Asterix &amp; Obelix XXL 2" are what a game named
                // "Pokémon Legends" and "Asterix & Obelix XXL 2" arrives as, and
                // neither "&" nor ";" is a character a title regex accepts. Only
                // names that hold an "&" are decoded, and only the entities HTML
                // defines: anything else is left as written.
                if (releaseTitle.Contains('&'))
                {
                    releaseTitle = System.Net.WebUtility.HtmlDecode(releaseTitle);
                }

                foreach (var replace in ParserCommon.PreSubstitutionRegex)
                {
                    if (replace.TryReplace(ref releaseTitle))
                    {
                        Logger.Trace($"Replace regex: {replace}");
                        Logger.Debug("Substituted with " + releaseTitle);
                    }
                }

                var simpleTitle = SimpleTitleRegex.Replace(releaseTitle);

                // TODO: Quick fix stripping [url] - prefixes.
                simpleTitle = ParserCommon.WebsitePrefixRegex.Replace(simpleTitle);
                simpleTitle = ParserCommon.WebsitePostfixRegex.Replace(simpleTitle);

                simpleTitle = ParserCommon.CleanTorrentSuffixRegex.Replace(simpleTitle);

                simpleTitle = CleanQualityBracketsRegex.Replace(simpleTitle, m =>
                {
                    // Preserve FitGirl/DODI brackets as they're needed for title parsing
                    if (Regex.IsMatch(m.Value, @"\b(FitGirl|DODI)\b", RegexOptions.IgnoreCase))
                    {
                        return m.Value;
                    }

                    if (QualityParser.ParseQualityName(m.Value).Quality != Qualities.Quality.Unknown)
                    {
                        return string.Empty;
                    }

                    return m.Value;
                });

                simpleTitle = GameTitlePatterns.RemoveReleaseTags(simpleTitle);

                var allRegexes = GameTitlePatterns.ReleaseShapes
                    .Concat(ReportGameTitleRegex)
                    .Concat(GameTitlePatterns.Fallbacks)
                    .ToList();

                if (isDir)
                {
                    allRegexes.AddRange(ReportGameTitleFolderRegex);
                }

                if (titleWasNormalized)
                {
                    allRegexes.AddRange(GameTitlePatterns.NormalizedFallbacks);
                }

                foreach (var regex in allRegexes)
                {
                    var match = regex.Matches(simpleTitle);

                    if (match.Count != 0)
                    {
                        Logger.Trace(regex);

                        // A permissive match is worth saying out loud: it accepts
                        // words no other shape does, so when it picks the wrong
                        // title there is otherwise no line in the log to point at.
                        if (GameTitlePatterns.NormalizedFallbacks.Contains(regex))
                        {
                            Logger.Debug("Matched '{0}' with the normalized-pass bare title shape", simpleTitle);
                        }

                        try
                        {
                            var result = ParseGameMatchCollection(match);

                            if (result != null)
                            {
                                var simpleReleaseTitle = SimpleReleaseTitleRegex.Replace(releaseTitle, string.Empty);

                                var simpleTitleReplaceString = match[0].Groups["title"].Success ? match[0].Groups["title"].Value : result.PrimaryGameTitle;

                                if (simpleTitleReplaceString.IsNotNullOrWhiteSpace())
                                {
                                    var titleGroup = match[0].Groups["title"];

                                    // The match ran on simpleTitle, which has had characters
                                    // stripped or replaced ("*Full*" loses its asterisks), so
                                    // its offsets only apply here when the text lines up.
                                    // Otherwise fall back to a plain replace.
                                    if (titleGroup.Success &&
                                        titleGroup.Index + titleGroup.Length <= simpleReleaseTitle.Length &&
                                        string.CompareOrdinal(simpleReleaseTitle, titleGroup.Index, titleGroup.Value, 0, titleGroup.Length) == 0)
                                    {
                                        simpleReleaseTitle = simpleReleaseTitle.Remove(titleGroup.Index, titleGroup.Length)
                                                                               .Insert(titleGroup.Index, simpleTitleReplaceString.Contains('.') ? "A.Game" : "A Game");
                                    }
                                    else
                                    {
                                        simpleReleaseTitle = simpleReleaseTitle.Replace(simpleTitleReplaceString, simpleTitleReplaceString.Contains('.') ? "A.Game" : "A Game");
                                    }
                                }

                                result.ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(simpleReleaseTitle);

                                var subGroup = GetSubGroup(match);
                                if (!subGroup.IsNullOrWhiteSpace())
                                {
                                    result.ReleaseGroup = subGroup;
                                }

                                // Check for release group from game-style release regex.
                                // Purely numeric captures are version components the
                                // regex backtracked into the group (Game.v1.2 -> "2");
                                // ReleaseGroupParser applies the same guard.
                                if (match[0].Groups["releasegroup"].Success && !match[0].Groups["releasegroup"].Value.IsNullOrWhiteSpace() &&
                                    !int.TryParse(match[0].Groups["releasegroup"].Value, out _))
                                {
                                    result.ReleaseGroup = match[0].Groups["releasegroup"].Value;
                                }

                                Logger.Debug("Release Group parsed: {0}", result.ReleaseGroup);

                                result.Languages = ReleaseNameRetries.ParseReleaseLanguages(simpleReleaseTitle, releaseTitle, result.ReleaseGroup);

                                Logger.Debug("Languages parsed: {0}", string.Join(", ", result.Languages));

                                result.Quality = QualityParser.ParseQuality(title);
                                Logger.Debug("Quality parsed: {0}", result.Quality);

                                result.GameVersion = GameVersionParser.Parse(title);
                                if (result.GameVersion.HasValue)
                                {
                                    Logger.Debug("Game version parsed: {0}", result.GameVersion);
                                }

                                result.ContentType = ContentTypeParser.ParseContentType(title);
                                if (result.ContentType != Model.ReleaseContentType.Unknown)
                                {
                                    Logger.Debug("Content type parsed: {0}", result.ContentType);
                                }

                                result.Platform = PlatformParser.ParsePlatform(title, result.ReleaseGroup);
                                result.PlatformString = PlatformParser.ParsePlatformString(title, result.ReleaseGroup);
                                if (result.Platform != Games.PlatformFamily.Unknown)
                                {
                                    Logger.Debug("Platform parsed: {0} ({1})", result.Platform, result.PlatformString);
                                }

                                if (result.Edition.IsNullOrWhiteSpace())
                                {
                                    result.Edition = ParseEdition(simpleReleaseTitle);
                                    Logger.Debug("Edition parsed: {0}", result.Edition);
                                }

                                result.ReleaseHash = GetReleaseHash(match);
                                if (!result.ReleaseHash.IsNullOrWhiteSpace())
                                {
                                    Logger.Debug("Release Hash parsed: {0}", result.ReleaseHash);
                                }

                                result.OriginalTitle = originalTitle;
                                result.ReleaseTitle = releaseTitle;
                                result.SimpleReleaseTitle = simpleReleaseTitle;

                                result.IgdbId = ParseIgdbId(simpleReleaseTitle);

                                return result;
                            }
                        }
                        catch (InvalidDateException ex)
                        {
                            Logger.Debug(ex, ex.Message);
                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                if (!title.ToLower().Contains("password") && !title.ToLower().Contains("yenc"))
                {
                    Logger.Error(e, "An error has occurred while trying to parse {0}", CleanseLogMessage.SanitizeLogParam(title));
                }
            }

            if (allowConsoleRetry)
            {
                var retriedResult = ReleaseNameRetries.ParseAsConsoleRelease(originalTitle, (name, normalized) => ParseGameTitle(name, isDir, false, false, normalized));

                if (retriedResult != null)
                {
                    return retriedResult;
                }
            }

            Logger.Debug("Unable to parse {0}", title);
            return null;
        }

        public static int ParseIgdbId(string title)
        {
            var match = ReportIgdbId.Match(title);
            if (match.Success)
            {
                if (match.Groups["igdbid"].Value != null)
                {
                    return int.TryParse(match.Groups["igdbid"].Value, out var igdbId) ? igdbId : 0;
                }
            }

            return 0;
        }

        public static string ParseEdition(string languageTitle)
        {
            // Use EditionRegex directly for better performance - it will find the edition anywhere in the string
            // without the O(n²) backtracking caused by the old ^.+? prefix pattern
            var editionMatch = EditionRegex.Match(languageTitle);

            if (editionMatch.Success && editionMatch.Groups["edition"].Value != null &&
                editionMatch.Groups["edition"].Value.IsNotNullOrWhiteSpace())
            {
                return editionMatch.Groups["edition"].Value.Replace(".", " ");
            }

            return "";
        }

        public static string ReplaceGermanUmlauts(string s)
        {
            var t = s;
            t = t.Replace("ä", "ae");
            t = t.Replace("ö", "oe");
            t = t.Replace("ü", "ue");
            t = t.Replace("Ä", "Ae");
            t = t.Replace("Ö", "Oe");
            t = t.Replace("Ü", "Ue");
            t = t.Replace("ß", "ss");
            return t;
        }

        public static string ToUrlSlug(string value, bool invalidDashReplacement = false, string trimEndChars = "-_", string deduplicateChars = "-_")
        {
            // First to lower case
            value = value.ToLowerInvariant();

            // Remove all accents
            value = value.RemoveAccent();

            // Replace spaces
            value = Regex.Replace(value, @"\s", "-", RegexOptions.Compiled);

            // Should invalid characters be replaced with dash or empty string?
            var replaceCharacter = invalidDashReplacement ? "-" : string.Empty;

            // Remove invalid chars
            value = Regex.Replace(value, @"[^a-z0-9\s-_]", replaceCharacter, RegexOptions.Compiled);

            // Trim dashes or underscores from end, or user defined character set
            if (!string.IsNullOrEmpty(trimEndChars))
            {
                value = value.Trim(trimEndChars.ToCharArray());
            }

            // Replace double occurrences of - or _, or user defined character set
            if (!string.IsNullOrEmpty(deduplicateChars))
            {
                value = Regex.Replace(value, @"([" + deduplicateChars + "]){2,}", "$1", RegexOptions.Compiled);
            }

            return value;
        }

        public static string CleanGameTitle(this string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return title;
            }

            // If Title only contains numbers return it as is.
            if (long.TryParse(title, out _))
            {
                return title;
            }

            // The single-character-word exception in NormalizeRegex exists to protect acronyms
            // ("N.K.L.E"), which must read the same whatever the separator, so collapse it first.
            var collapsed = CleanTitleSeparatorRegex.Replace(title, " ");

            return ReplaceGermanUmlauts(NormalizeRegex.Replace(collapsed, string.Empty).ToLowerInvariant()).RemoveAccent();
        }

        /// <summary>
        /// What is left of <paramref name="title"/> once <paramref name="cleanGameTitle"/>
        /// has been consumed off the front, or null when the game's title is not
        /// a WHOLE-WORD prefix of it.
        /// </summary>
        /// <remarks>
        /// Each candidate prefix is cleaned as a whole rather than word by word,
        /// because <see cref="CleanGameTitle"/> drops articles ("of", "the") and
        /// so is not distributive over words.
        ///
        /// Shared by ReleaseTitleRules (which asks whether a release reads as an
        /// add-on OF a game) and GameComponentMatcher (which asks which DLC slot
        /// of that game the add-on is), so the two agree on where a game's title
        /// ends and the add-on's own name begins (#212).
        /// </remarks>
        public static string GetTitleRemainder(string title, string cleanGameTitle)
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

        public static string NormalizeGameTitle(string title)
        {
            title = SpecialEpisodeWordRegex.Replace(title, string.Empty);
            title = PunctuationRegex.Replace(title, " ");
            title = DuplicateSpacesRegex.Replace(title, " ");

            return title.Trim().ToLowerInvariant();
        }

        public static string NormalizeTitle(string title)
        {
            if (title == null)
            {
                return string.Empty;
            }

            title = PunctuationRegex.Replace(title, string.Empty);
            title = ArticleWordRegex.Replace(title, string.Empty);
            title = DuplicateSpacesRegex.Replace(title, " ");
            title = SpecialCharRegex.Replace(title, string.Empty);

            return title.Trim().ToLowerInvariant();
        }

        public static string SimplifyReleaseTitle(this string title)
        {
            return SimpleReleaseTitleRegex.Replace(title, string.Empty);
        }

        public static bool HasMultipleLanguages(string title)
        {
            return MultiRegex.IsMatch(title);
        }

        private static ParsedGameInfo ParseGameMatchCollection(MatchCollection matchCollection)
        {
            if (!matchCollection[0].Groups["title"].Success || matchCollection[0].Groups["title"].Value == "(")
            {
                return null;
            }

            var gameName = matchCollection[0].Groups["title"].Value.Replace('_', ' ');
            gameName = NormalizeAlternativeTitleRegex.Replace(gameName, " AKA ");
            gameName = RequestInfoRegex.Replace(gameName, "").Trim(' ');

            // In a dot-separated name a doubled dot is an abbreviation's own dot
            // followed by the separator ("Arena.Capt..E.Shadow"), so the pair
            // becomes one dot and a space. The loop below then has to be told
            // that the dot belongs to the word before it, which is what the flag
            // carries: otherwise the single letter after it reads as the start of
            // an acronym and the dot lands on the wrong token ("Capt E. Shadow").
            var hasAbbreviationDot = ReleaseNameRetries.DoubledSeparatorDotRegex.IsMatch(gameName);

            gameName = ReleaseNameRetries.DoubledSeparatorDotRegex.Replace(gameName, ". ");

            var parts = gameName.Split('.');
            gameName = "";
            var n = 0;
            var previousAcronym = false;
            var nextPart = "";
            foreach (var part in parts)
            {
                if (parts.Length >= n + 2)
                {
                    nextPart = parts[n + 1];
                }
                else
                {
                    nextPart = "";
                }

                // Treat single non-numeric, non-article characters as abbreviations (preserve period)
                // when continuing an acronym sequence, or when not at end of title and not before a number
                // Examples: "Dragon.Ball.Z.Kakarot" → "Dragon Ball Z. Kakarot", "R.I.P.D" → "R.I.P.D."
                if (part.Length == 1 && part.ToLower() != "a" && !int.TryParse(part, out _) &&
                    (previousAcronym || (n < parts.Length - 1 && !int.TryParse(nextPart, out _))))
                {
                    gameName += part + ".";
                    previousAcronym = true;
                }
                else if (part.ToLower() == "a" && (previousAcronym || nextPart.Length == 1))
                {
                    gameName += part + ".";
                    previousAcronym = true;
                }
                else if (nextPart.Length > 0 && char.IsWhiteSpace(nextPart[0]) &&
                         (hasAbbreviationDot || WhitespaceRegex.IsMatch(part)))
                {
                    // The dot that ended this part was followed by whitespace: it
                    // is an abbreviation's own dot and belongs to this word. The
                    // next part supplies the space, so none is added here.
                    // Either the doubled dot said so outright, or the part itself
                    // contains whitespace, meaning the name is space-separated and
                    // a dot inside it is part of a word. Without that second test
                    // a dot-separated name standing next to a stray space would
                    // qualify, and its separator is just a separator
                    // ("Game.title. AKA.Other.Name").
                    if (previousAcronym && part.Length > 0 && !char.IsWhiteSpace(part[0]) && part[0] != ':' && part[0] != '-')
                    {
                        gameName += " ";
                    }

                    previousAcronym = false;
                    gameName += part + ".";
                }
                else if (part.ToLower() == "dr")
                {
                    gameName += part + ".";
                    previousAcronym = true;
                }
                else
                {
                    if (previousAcronym)
                    {
                        // Don't add space if next part starts with punctuation or whitespace
                        if (part.Length > 0 && !char.IsWhiteSpace(part[0]) && part[0] != ':' && part[0] != '-')
                        {
                            gameName += " ";
                        }

                        previousAcronym = false;
                    }

                    gameName += part + " ";
                }

                n++;
            }

            gameName = gameName.Trim(' ');

            // Collapse multiple whitespace into single space
            gameName = Regex.Replace(gameName, @"\s{2,}", " ");

            int.TryParse(matchCollection[0].Groups["year"].Value, out var airYear);

            ParsedGameInfo result;

            result = new ParsedGameInfo { Year = airYear };

            if (matchCollection[0].Groups["edition"].Success)
            {
                result.Edition = matchCollection[0].Groups["edition"].Value.Replace(".", " ");
            }

            var gameTitles = new List<string>();
            gameTitles.Add(gameName);

            // Delete parentheses of the form (aka ...).
            var unbracketedName = BracketedAlternativeTitleRegex.Replace(gameName, "$1 AKA $2");

            // Split by AKA and filter out empty and duplicate names.
            gameTitles
                .AddRange(AlternativeTitleRegex
                        .Split(unbracketedName)
                        .Where(alternativeName => alternativeName.IsNotNullOrWhiteSpace() && alternativeName != gameName));

            result.GameTitles = gameTitles;

            Logger.Debug("Game Parsed. {0}", result);

            return result;
        }

        private static bool ValidateBeforeParsing(string title)
        {
            if (title.ToLower().Contains("password") && title.ToLower().Contains("yenc"))
            {
                Logger.Debug("");
                return false;
            }

            if (!title.Any(char.IsLetterOrDigit))
            {
                return false;
            }

            var titleWithoutExtension = FileExtensions.RemoveFileExtension(title);

            if (RejectHashedReleasesRegex.Any(v => v.IsMatch(titleWithoutExtension)))
            {
                Logger.Debug("Rejected Hashed Release Title: " + title);
                return false;
            }

            return true;
        }

        private static string GetSubGroup(MatchCollection matchCollection)
        {
            var subGroup = matchCollection[0].Groups["subgroup"];

            if (subGroup.Success)
            {
                return subGroup.Value;
            }

            return string.Empty;
        }

        private static string GetReleaseHash(MatchCollection matchCollection)
        {
            var hash = matchCollection[0].Groups["hash"];

            if (hash.Success)
            {
                var hashValue = hash.Value.Trim('[', ']');

                if (hashValue.Equals("1280x720"))
                {
                    return string.Empty;
                }

                return hashValue;
            }

            return string.Empty;
        }
    }
}
