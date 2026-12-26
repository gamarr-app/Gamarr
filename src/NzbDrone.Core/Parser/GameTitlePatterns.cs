using System.Text.RegularExpressions;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// The title shapes of game releases, which <see cref="Parser"/> tries around
    /// the ones it shares with Radarr, and what has to come off a name before any
    /// of them reads it. Order is significant: the first shape that matches names
    /// the game.
    /// </summary>
    internal static class GameTitlePatterns
    {
        // The release tags a dotted scene name carries between its version and its
        // group: "Game.v1.5.REPACK2-GROUP", "Game.v3.618.MULTi22.REPACK-GROUP",
        // "Game.v1.512.105.0.Incl.DLC-GROUP". They are metadata of the release, not
        // part of the game's name, so the shape that reads the version takes them
        // off the title. The vocabulary is closed on purpose: the same position
        // also holds words that scene releases keep in the title ("Win11", "GOG",
        // see The.Settlers.3.Ultimate.Collection.v1.60.Win11.GOG-DINOByTES), and an
        // open "anything up to the group" tail would take those too.
        private const string SceneVersionTags = @"(?:[._](?:REPACK\d*|MULTi\d*|PROPER|READNFO|INTERNAL|NFOFIX|DIRFIX|SAMPLEFIX|RERIP|Incl|All|DLCs?))+";

        // A "+" glued onto the version opens a bundle list, the way a repacker
        // writes "v1.06 + DLCs + Bonus Content + Windows 7 Fix" in a dotted name:
        // "Game.v1.06+.DLC+.Bonus.Content.+Windows.7.Fix.Repack-GROUP". Everything
        // up to the group is that list. Needs the "+", which no title carries
        // right behind a version, so the free tail cannot reach into a title.
        private const string SceneVersionBundle = @"\+[^-]*";

        // "Build <id>" (GOG build ids are hex), optionally with what the build is
        // bundled with ("+ Bonus Content"), in front of a repacker's bracket:
        // "Game Name Bundle, GOG Build a0a063ab + Bonus Content [FitGirl Repack]".
        // Release metadata, not part of the game's name.
        private const string RepackBuildClause = @"(?:,?\s+(?:GOG\s+)?Build\s+[0-9a-z]+\b(?:\s*\+[^\[\]]*?)?)?";

        // Trailing decoration a tracker appends AFTER the scene group:
        // "Game.Name-RUNE (2015) [Enhanced 2025]". A leading "(year)" is read as
        // the release year; any further (..) or [..] groups are discarded. Without
        // this the two hyphen-group shapes below (anchored at the group) never see
        // such a name, and the year regex further down claims it with the group
        // still glued to the title ("Game Name-RUNE"), which matches no game.
        private const string TrailingYearAndTagsSuffix = @"(?:\s*\((?<year>(?:19|20)\d{2})\))?(?:\s*(?:\[[^\]]*\]|\([^)]*\)))*";

        // The letters a bare game title is made of, as Unicode classes. The word
        // shapes below used to spell them [A-Z] and [a-z], so "Pokémon", "Café"
        // and every title with an accented or non-Latin cased letter matched
        // nothing and the release parsed to null (43 of the 721 names in a sweep
        // of real Switch releases). \p{Lu} and [\p{Ll}\p{M}] are strict supersets of the ASCII
        // classes, so every name that matched before still matches the same way:
        // the cased shapes still need an upper-case letter followed by lower-case
        // ones, which is what keeps an all-caps token ("NSW", a release group) out
        // of a title word in the raw pass. \p{M} is a combining mark, for an
        // accent written as its own character.
        private const string BareUpper = @"\p{Lu}";
        private const string BareLower = @"[\p{Ll}\p{M}]";

        // The body of a bare game title - no anchors, no capture group - as used
        // by the terminal fallback regex and by the DLC-component shape just
        // above it. One definition, so a title that is good enough for one is
        // good enough for the other. See the comment on the fallback for why each
        // word shape is what it is; the first word is stricter than the rest
        // (no leading lowercase) so an all-lowercase hash cannot match.
        private const string BareTitleFirstWord =
            BareUpper + BareLower + @"*(?:-(?:" + BareUpper + BareLower + @"*|" + BareLower + @"+|\d+))+|" +
            BareUpper + BareLower + @"+(?:" + BareUpper + BareLower + @"+)*|" +
            @"\d+" + BareUpper + BareLower + @"*";

        private const string BareTitleWord =
            BareUpper + BareLower + @"*(?:-(?:" + BareUpper + BareLower + @"*|" + BareLower + @"+|\d+))+|" +
            @"[\p{Lu}\p{Ll}]" + BareLower + @"*(?:" + BareUpper + BareLower + @"+)*|" +
            @"\d+" + BareUpper + BareLower + @"*|" +
            @"\d{1,4}(?:st|nd|rd|th)|\d{1,4}";

        // An abbreviated word carries its own dot ("Capt. E Shadow", "Vol. II").
        // The dot is only allowed immediately before a separator or the end of the
        // name, which is what keeps a dot-separated scene name out of here: in
        // "Ace.Fight.Arena" no dot is followed by whitespace, so "Ace." is not a
        // word and the name still fails as it always has. Without this a single
        // abbreviation dot sank the whole parse - every word shape below is
        // letters and digits only, so "Capt." matched nothing at all.
        private const string BareTitleAbbreviationDot = @"(?:\.(?=\s|$))?";

        // The punctuation a title puts at the end of a word - "Pokemon Let's Go,
        // Eevee!", "Button Button Up!", "Who's There?" - and the apostrophe that
        // makes a word possessive, straight or typographic.
        private const string BareTitleWordEnd = @"(?:['\u2019]\p{Ll}+)?" + BareTitleAbbreviationDot + @"(?:[!?]+(?=\s|$))?";

        // What may stand between two words of a bare title: a colon or comma glued
        // to the word before, a dash, a plus or an ampersand with a space on each
        // side ("Mario & Luigi", "Super Mario 3D World + Bowser's Fury"), the
        // full-width colon Japanese titles use, or plain whitespace. Each
        // alternative is anchored on something the others cannot start with, so
        // no input can be split between them in more than one way.
        private const string BareTitleSeparator = @"[:,]\s+|\s+[-\u2013\u2014]\s+|\s+[+&]\s+|\s*\uFF1A\s*|\s+";

        // All-caps words that are release metadata, not part of a game name.
        // Excluded from the permissive word class below, because neither
        // normaliser is guaranteed to have taken every such token away: the
        // region strip of "<Game> REPACK NSW-GRP" anchors on NSW and hands back
        // "<Game> REPACK". Without this the permissive class would read that
        // leftover as a title word and the release would match no game - the
        // same #209 failure the region strip exists to fix, one token later.
        // Vocabulary mirrors ConsoleTitleParser's region/platform tokens and
        // mixed-case scene tags, plus the component markers that have their own
        // shapes above the fallback.
        private const string BareTitleMetadataWord = @"(?:NSW|NSP|NSZ|XCI|NUP|WUX|WUD|CIA|EUR|USA|JPN|JAP|ASIA|KOR|CHN|TWN|HKG|LATAM|PAL|NTSC|INT|INTERNAL|READNFO|NFOFIX|DIRFIX|SAMPLEFIX|RERIP|PROPER|REPACK|MULTI|DLC|DLCS|UPDATE|PATCH|KIOSK|DEMO|TRIAL|PREVIEW|UPD|BK|CD|OST|AIO)\b";

        // A word in a script with no case also carries the punctuation Japanese and
        // Chinese titles join and bracket their words with: the katakana middle dot
        // ("ソードアート・オンライン"), the full-width ampersand and hyphen, a slash or
        // ampersand between the two halves of a bilingual name
        // ("歧路旅人/オクトパストラベラー"), a tilde inside the word, and a wave or en
        // dash glued to the word it opens and closes ("～アーランドの錬金術士～",
        // "–ホロウ・リアリゼーション–"). Each joiner has a letter on both sides and the
        // word must hold a caseless letter, so a Latin "Game/Title" is not one.
        private const string CaselessWord =
            @"[~\uFF5E\u301C\u2013\u2014\uFF0D]?(?=[\p{L}\p{M}\p{Nd}]*\p{Lo})[\p{L}\p{M}\p{Nd}]+" +
            @"(?:[\u30FB\uFF65\uFF06\uFF0F\uFF0D&/~\uFF5E][\p{L}\p{M}\p{Nd}]+)*[~\uFF5E\u301C\u2013\u2014\uFF0D]?";

        // The extra word shapes that are only safe on a NORMALISED pass, i.e.
        // one whose title came back from ConsoleTitleParser.Normalize or
        // RemoveRegionMetadata and therefore no longer carries the dump,
        // platform, region or group tokens (#222): an all-caps brand or acronym
        // word ("ABCD", "NBA", "WRC24"), a digit-led token ("2K24") and a word
        // with a number glued on ("Caligula2", "Persona5").
        // These must NEVER be offered on the first, raw pass - see the comment
        // on the DLC-component shape for why.
        //
        // Two more are in the same position, for the same reason. A word in a
        // script with no case (Japanese, Chinese, Korean, ...: "ロックマンX") cannot
        // be told apart by shape, so the test is that it holds at least one
        // caseless letter and nothing but letters, marks and digits; and in the
        // FIRST word a single capital ("A Simple Life", "I Am Titan"), a number
        // or an ordinal ("50 Pinch Barrage!", "8th Millennium"), each followed by
        // whitespace. On a raw name any of them would let ordinary prose and
        // numbered strings read as a game ("30 Rock", "A to Z"), which the strict
        // fallback has never done; on a name a console retry has already cleaned
        // there is evidence it is a dump's title.
        private const string NormalizedBareTitleExtraWord = @"(?!" + BareTitleMetadataWord + @")\p{Lu}{2,}\d*|\d+\p{Lu}+\d*|\p{Lu}" + BareLower + @"+\d{1,2}|" + CaselessWord;

        private const string NormalizedBareTitleExtraFirstWord = NormalizedBareTitleExtraWord + @"|\d{1,4}(?:st|nd|rd|th)(?=\s)|\d{1,4}(?=\s)|\p{Lu}(?=\s)";

        // One template, two instantiations, so the strict body stays exactly
        // what it has always been and the permissive one can only ever differ by
        // the extra word shapes.
        private static string BuildBareTitleBody(string firstWord, string word)
        {
            return @"(?:" + firstWord + @")" + BareTitleWordEnd + @"(?:(?:" + BareTitleSeparator + @")#?(?:" + word + @")" + BareTitleWordEnd + @")*";
        }

        private static readonly string BareTitleBody = BuildBareTitleBody(BareTitleFirstWord, BareTitleWord);

        private static readonly string NormalizedBareTitleBody = BuildBareTitleBody(
            BareTitleFirstWord + "|" + NormalizedBareTitleExtraFirstWord,
            BareTitleWord + "|" + NormalizedBareTitleExtraWord);

        // The add-on vocabulary a component release carries after the game's own
        // title, as used by the DLC-component shape below. Shared with
        // ContentTypeParser's add-on marker check so the title parser and the
        // title-prefix game match agree on what may follow a game title (#206).
        internal const string ComponentWaveSuffix = @"(?:Wave|Part|Vol(?:ume)?|Pack|Chapter|Season)\s+\d+(?:\s*-\s*\d+)?";
        internal const string ComponentDlcSuffix = @"DLCs?(?:\s+(?:Unlocker|Pack|Bundle))?";

        // Tags a tracker puts between the game name and its "(year)": a version
        // ("(v1.03)") or a console container ("(NUP)", "[NSP]"). The year regexes
        // take everything before the year as the title, so these ended up in it
        // ("Disco Elysium: The Final Cut (v1 03)", "Xenoblade Chronicles 2 (NUP)",
        // #288). Only when a year follows: elsewhere the dedicated version and
        // console shapes (and the console retry) already handle them.
        private static readonly Regex TagsBeforeYearRegex = new Regex(
            @"(?:[\s_]*(?:\((?:v\d[\w.-]*|NSP|NSZ|XCI|NUP)\)|\[(?:v\d[\w.-]*|NSP|NSZ|XCI|NUP)\]))+(?=[\s_]*[\[(](?:19|20)\d{2}[\])])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // A build hash written like a version: "Game.v5a8522d9-CODEX". Eight hex
        // digits with at least one letter, so a date-style "v20251216" is left as
        // the version it is. Taken with its leading separator so the group
        // still follows the title directly.
        private static readonly Regex BuildHashVersionRegex = new Regex(
            @"[\s._-]v(?=[0-9a-f]{8}(?![0-9a-z]))(?=[0-9]*[a-f])[0-9a-f]{8}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Scene, repacker and tracker shapes, tried first.
        internal static readonly Regex[] ReleaseShapes = new[]
        {
            // Scene release with version AND platform suffix: "Sandwalkers.v2.2.3.Linux-I_KnoW" → "Sandwalkers"
            // MUST BE FIRST - Strip version and platform suffix before release group
            // Optional middle tokens cover "v2.52.incl.DLC.MacOS-BiGMAC" style names
            new Regex($@"^(?<title>.+?)[._]v\d+(?:[._]\d+)*(?:[._][^-]*?)?[._](?:Linux|MacOS|Mac|Win(?:dows)?|x64|x86)-(?<releasegroup>{SceneGroups.HyphenAlternation})$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Scene release with platform suffix (dot-separated, no version): "Lust.Theory.Season.3.MacOS-I_KnoW" → "Lust Theory Season 3"
            // MUST BE EARLY - Strip platform suffix using greedy match
            new Regex($@"^(?<title>.+?)\.(?:Linux|MacOS|Mac|Win(?:dows)?|x64|x86)-(?<releasegroup>{SceneGroups.HyphenAlternation})$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // German language releases: "Game.German-DELiGHT" → "Game"
            // MUST BE EARLY - Strip .German suffix before release group
            new Regex(@"^(?<title>.+?)[._]German-(?<releasegroup>DELiGHT|RUNE|TENOKE|CODEX|PLAZA|SKIDROW)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Update/Patch releases with version: "Game.Name.Update.v1.2.3-GROUP" or "Game.Name.Update.3.0-GROUP" - MUST BE BEFORE version regex
            // Title stops at ".Update." or " Update " - handles both dot and space separated formats
            // Now handles version with or without 'v' prefix
            new Regex(@"^(?<title>(?![(\[]).+?)[._\s](?:Update|Patch)[._\s]+v?[\d.]+.*?-(?<releasegroup>[A-Za-z0-9_]+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // GOG release with version: GameName.v1.2.3.GOG-DELiGHT or GameName.v1.0.hotfix5.GOG-DELiGHT
            // Must be before general version regex to handle .GOG. marker between version and group
            // Only matches DELiGHT group (other groups like DINOByTES keep version in title)
            new Regex(@"^(?<title>(?![(\[]).+?)[._]v\d+[^-]*[._]GOG-(?<releasegroup>DELiGHT)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Game release with version (but NOT Update releases): GameName.v1.2.3-GROUP or GameName.v1.4.0g-GROUP
            // Negative lookbehind ensures we don't match if title ends with ".Update" or "_Update"
            // Handles letter suffixes like v1.4.0g, v0.4.2f7, and the release tags
            // between version and group: GameName.v1.2.Repack-GROUP,
            // GameName.v1.2.REPACK2-GROUP, GameName.v1.2.MULTi22.REPACK-GROUP and
            // GameName.v1.2.Incl.DLC-GROUP (SceneVersionTags), or a "+" bundle list
            // (GameName.v1.06+.DLC+.Bonus.Content.Repack-GROUP, SceneVersionBundle).
            // The group must contain at least one letter so a trailing version
            // component can't be backtracked into it (Factorio.v1.1.107 must not
            // parse as version=1.1, group=107).
            new Regex($@"^(?<title>(?![(\[]).+?(?<![._]Update))[._]v(?<version>\d+(?:\.\d+)*[a-z]*\d*)(?:(?:[._]REPACK)?[._-]|{SceneVersionTags}-|{SceneVersionBundle}-)(?<releasegroup>(?=[A-Za-z0-9_]*[A-Za-z])[A-Za-z0-9_]+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Scene release with version, MULTi language marker, then group:
            // "Owlboy.v1.3.6613.28019.MULTI13-SiMPLEX" -> "Owlboy".
            // Must be before the generic MULTi/Repack fallback, otherwise the
            // version is captured as part of the title.
            new Regex(@"^(?<title>(?![(\[]).+?)[._]v(?<version>\d+(?:\.\d+){1,3})[._]MULTI?\d*-(?<releasegroup>[A-Za-z0-9_]+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Plain tracker release with title, dotted version, and numeric build/id:
            // "Owlboy 1.3.7013.40181 (35964)" -> "Owlboy".
            new Regex(@"^(?<title>(?![(\[]).+?)\s+\d+(?:\.\d+){1,3}\s+\(\d+\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Bracketed platform/language tracker release:
            // "[PS4] Owlboy [EUR/RUS] (v1.00)" -> "Owlboy".
            new Regex(@"^\[(?:PS\d|PSP|VITA|XBOX(?:\s*360|\s*ONE|\s*SERIES)?|SWITCH|NSW|PC|WIN(?:DOWS)?)\]\s*(?<title>[^\[]+?)\s*(?:\[[^\]]+\]\s*)*\(v\d+(?:\.\d+)*\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Game release with date-based version: "Hades II v2025.08.03" or "Game Name v2025.06.18"
            // Must be before year patterns to avoid v2025 being parsed as year
            new Regex(@"^(?<title>(?![(\[]).+?)\s+v(?<year>\d{4})\.(?<version>\d{2}\.\d{2})$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Game release with European date-based version: "The Witness v24.01.2019" (DD.MM.YYYY format)
            new Regex(@"^(?<title>(?![(\[]).+?)\s+v(?<version>\d{2}\.\d{2})\.(?<year>\d{4})$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Game release with parenthesized version: "Hades II (v2025.06.18)" or "Game (v1.2.3)"
            new Regex(@"^(?<title>(?![(\[]).+?)\s*\(v(?<version>\d+(?:\.\d+)+)\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Game release with parenthesized metadata and optional bracketed repack group:
            // "DARQ: Complete Edition (v1.3 + 2 DLCs, MULTi19) [FitGirl Repack]"
            // "Game Name (v2.0 + All DLCs, MULTi10) [DODI Repack]"
            // "Game Name (v1.5 + 3 DLCs)"
            // Note: [FitGirl Repack] may be stripped by CleanQualityBracketsRegex before matching
            new Regex(@"^(?<title>(?![(\[]).+?)\s*\(v\d+[^)]*\)(?:\s*\[(?:FitGirl|DODI|XATAB|Elamigos|CorePack|KaOs)[-_. ]*(?:Monkey\s+)?Repack\])?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // r4v3n release group format: "Game Title r4v3n Edition v123"
            // r4v3n is a scene-style group, title stops at "r4v3n"
            new Regex(@"^(?<title>(?![(\[]).+?)\s+(?<releasegroup>r4v3n)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // FitGirl/DODI bracket format with year-colon in title: "Dead Space (2023): Digital Deluxe Edition (Build...) [FitGirl Repack]"
            // Title includes the year when followed by colon (official game naming)
            // Stops at the Build/version parenthesis
            new Regex(@"^(?<title>.+?\(\d{4}\):\s*[^(]+?)\s*\([^)]+\)\s*\[(?:FitGirl|DODI)(?:\s+(?:Monkey\s+)?Repack)?(?:,\s*[^\]]+)?\]$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // FitGirl/DODI bracket format with year as metadata: "Game Remake (2023) Digital Deluxe Edition (Build...) [DODI Repack]"
            // Year without colon is release metadata - extract title before the year
            // Allows text between year and build info parentheses
            new Regex(@"^(?<title>[^(]+?)\s*\(\d{4}\)[^(\[]*\([^)]+\)\s*\[(?:FitGirl|DODI)(?:\s+(?:Monkey\s+)?Repack)?(?:,\s*[^\]]+)?\]$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // FitGirl/DODI bracket format with parenthetical info: "Game Name (v1.2.3 + DLC, MULTi##) [FitGirl Repack]"
            // Title stops at opening parenthesis of version info
            // Handles multiple parenthetical groups like "(2023) (Build 12345, MULTi13)" before [DODI Repack]
            // A dotted version written before the parentheses ("Game Name v0.411.140.0 (233194) [FitGirl Repack]")
            // is the release's version, not the end of the name, so the title stops in front of it.
            new Regex(@"^(?<title>[^(]+?)(?:\s+v\d+(?:[._]\d+)+)?\s*(?:\([^)]*\)\s*)+\[(?:FitGirl|DODI)(?:\s+(?:Monkey\s+)?Repack)?(?:,\s*[^\]]+)?\]$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // The same, with the tracker decoration after the repacker bracket:
            // "Game Name Bundle, GOG Build a0a063ab + Bonus Content [FitGirl Repack] (2019) [GOG Edition 2019] [Windows / Multi-Language / P2P Full Repack]".
            // The shape below is anchored at the bracket, so such a name missed it and the
            // year regex took everything before "(2019)" as the title, repacker bracket
            // included (#288). The decoration is REQUIRED so an undecorated name is
            // still read by the shape below, and the year it holds is kept. A "Build <id>"
            // clause (GOG build ids are hex) is release metadata, not part of the title.
            new Regex(@"^(?<title>.+?)" + RepackBuildClause + @"\s+\[(?:FitGirl|DODI)(?:\s+(?:Monkey\s+)?Repack)?(?:,\s*[^\]]+)?\](?=\s*[(\[])" + TrailingYearAndTagsSuffix + "$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Simple bracket format without version: "Game Name [FitGirl Repack]" or "Game Name [DODI Repack]" or "Hytale [DODI Repack]"
            // Also handles trailing info: "Game [FitGirl Repack, Selective Download - from 9.5 GB]"
            // Must come AFTER parenthetical patterns - this is the fallback for simple titles without parens
            // A "Build <id>" clause before the bracket is release metadata and stays out of the title.
            new Regex(@"^(?<title>.+?)" + RepackBuildClause + @"\s+\[(?:FitGirl|DODI)(?:\s+(?:Monkey\s+)?Repack)?(?:,\s*[^\]]+)?\]$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // PORTABLE release format: "Game Name (year) [PORTABLE]" or "Game Name (year) + DLC [PORTABLE]"
            // Title stops at opening parenthesis or before bracket
            new Regex(@"^(?<title>[^(\[]+?)(?:\s*\((?<year>\d{4})\))?(?:\s*\+[^\[]+)?\s*\[(?:Crack\s*V?\d*\.?\d*\s*)?\]?\s*\[PORTABLE\]$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // CRACK release format: "Game Name (year)[CRACK 1.1][AMD+Intel]"
            new Regex(@"^(?<title>[^(\[]+?)(?:\s*\((?<year>\d{4})\))?\s*\[CRACK\s*[\d.]+\]", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // CRACKFIX/PROPER format: "Game Name CRACKFIX-group" or "Game Name PROPER-group"
            new Regex(@"^(?<title>(?![(\[]).+?)\s+(?:CRACKFIX|PROPER)-(?<releasegroup>\w+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Simple game with version in parentheses: "Manor Lords (v2025.12.21)" or "Palworld (v0.7)"
            // Title stops at opening parenthesis with version, handles &/+ for DLCs
            new Regex(@"^(?<title>[^(\[]+?)\s*\(v[\d.]+(?:\s*[&+][^)]+)?\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Update/Patch/Language Pack releases: "Game Update v1.2-CODEX" or "Game.Update.v1.2-RUNE" or "Game.Update.3.0-RUNE"
            // Title stops at Update/Patch/Language Pack keywords, but not if version info comes before
            // Negative lookahead ensures we don't capture title with version info before "Patch"
            // Exclude strings starting with DL (handled by DL prefix pattern) and metadata patterns like "redkit update"
            // Handles both space-separated (Game Name Update v1.0) and dot-separated (Game.Name.Update.v1.0) formats
            // Now also handles version without 'v' prefix (Update.3.0 or Update 1.2.3)
            new Regex(@"^(?!DL\s)(?<title>(?![(\[])(?:(?![\s._]v\d).)+?)[.\s]+(?:Update|Patch|Language[\s._-]?Pack)(?:[.\s]+v?[\d.]|\s*[-_]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Simple game with space-separated version: "DuneCrawl v1.01" or "Schedule I v0.4.2f7"
            new Regex(@"^(?<title>(?![(\[]).+?)\s+v\d+(?:\.\d+)*[a-z]*\d*$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Year-hyphen-repacker format: "Game.Title.2018-FitGirl.Repack" → "Game Title"
            // Title stops at year when followed by hyphen and REPACKER (not scene groups)
            // Scene groups like PLAZA, CODEX keep the year in the title
            new Regex(@"^(?<title>(?![(\[]).+?)[._](?<year>(19|20)\d{2})[-_](?:FitGirl|DODI|XATAB|Elamigos|CorePack|KaOs)(?:[._-]?Repack)?", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Scene release ending with space + scene group (no hyphen): "Hogwarts Legacy Deluxe Edition EMPRESS"
            // Must be before flexible version matching to avoid partial matches
            // Note: GOG excluded here - handled by GOG-specific pattern below
            new Regex(@"^(?<title>.+?)\s+(?<releasegroup>CODEX|PLAZA|SKIDROW|CPY|EMPRESS|FLT|HOODLUM|RELOADED|PROPHET|DARKSiDERS|TiNYiSO|RUNE|TENOKE|DELiGHT)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Russian repacker format: "Game Name 2016 PC RePack от xatab" or "Game Name v1.0 2022 PC RePack от R.G. Механики"
            // Title stops at version indicator (v followed by digits) or year before PC
            // Version pattern handles formats like "v 1.03u5" (letter+digit suffixes), DLC with or without count
            // NOTE: the version-suffix group must stay unambiguous. The previous
            // (?:[a-z]+\d*)* form was a nested quantifier over letter runs and
            // backtracked exponentially (2^n) on any title with a long word after
            // "v1.0", freezing search threads on indexer-controlled input.
            new Regex(@"^(?<title>(?![(\[]).+?)(?=\s+v\s*\d|\s+(19|20)\d{2}\s+PC)(?:\s+v[\s\d.]+(?:[a-z]+(?:\d+[a-z]+)*\d*)?(?:\s+(?:\d+\s+)?DLCs?)?)?(?:\s+(?<year>(19|20)\d{2}))?\s+PC\s+(?:RePack|Rip)\s+(?:от|by|from)\s+(?:xatab|R\.?G\.?\s*(?:Механики|Механіки|Mechanics|Catalyst|Freedom|SteamGames)?|FitGirl|DODI|Chovka|Decepticon|Wanterlude|Let.?sPlay)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Switch emulator format: "Nintendo Switch Game Name NSP/NSZ/NUP RUS Multi10" or "Game Name Switch Emulators"
            // Stop title at version number (v1 or similar) or at Switch marker if no version
            new Regex(@"^(?:Nintendo\s+Switch\s+)?(?<title>(?![(\[]).+?)(?=\s+v\d|\s+(?:NSP|NSZ|XCI|NUP|Switch\s+Emulators?|Ryujinx|Suyu)\b).*?(?:NSP|NSZ|XCI|NUP|Switch\s+Emulators?|Ryujinx|Suyu)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // DL prefix format with GOG ending: "DL Hollow Knight L RUS ENG 8 2017 Arcade ... GOG"
            // Title stops at "L" followed by language markers - must come before general GOG pattern
            new Regex(@"^DL\s+(?<title>(?![(\[]).+?)\s+L\s+(?:RUS|ENG|MULTi).+\bGOG$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // GOG release format without brackets: "Game Name GOG" or "Game Name live v4 1 1 win gog"
            // Stop before 'live', version indicators, or 'win/mac/linux' platform
            new Regex(@"^(?<title>(?![(\[]).+?)(?:\s+(?:live|v\s*\d|win|mac|linux|\d{4}\s+(?:Arcade|RPG|Adventure|FPS|TPS|Action|Strategy|Puzzle|Simulation|Sports|Racing|MMORPG)))\b.+?\bGOG\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Simple GOG format with parentheses: "Game Name (GOG)"
            new Regex(@"^(?<title>(?![(\[]).+?)\s*\(GOG\)$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // DL prefix format without brackets: "DL Game Name P RUS ENG 8 2017 Arcade..." (for stripped brackets)
            // P = Portable marker, L = some other marker - strip both from title
            // NOTE: the title may not contain "[" at all, not merely start with it.
            // RUS/ENG/MULTi are exactly what lives inside a "[...]" language tag,
            // so a lazy ".+?" stops at the SECOND marker in "[RUS (Mod.) ENG]" and
            // hands back "Game Name [RUS (Mod.)" as the title. That fails silently
            // as an unknown game rather than as a parse error, which is the harder
            // one to see in the logs. A name whose markers are bracketed belongs to
            // the bracketed shapes above, or to the console retry.
            new Regex(@"^(?:DL\s+)?(?<title>(?![(\[])[^\[]+?)\s+(?:P\s+)?(?:L\s+)?(?:RUS|ENG|MULTi)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // DODI/FitGirl repack with YEAR PC before version: "Title 2024 PC v1... DODI-Repack"
            // Title stops at year when followed by "PC" - must be before flexible version pattern
            new Regex(@"^(?<title>(?![(\[]).+?)(?=\s+(19|20)\d{2}\s+PC).*?(?:DODI|FitGirl)[-_. ]?Repack", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Flexible game release with version anywhere: "ELDEN RING Deluxe Edition v1.03.2" or "Game Name v1 2 3"
            // Captures title up to the first "v" followed by version-like numbers
            // Negative lookbehind prevents matching when title ends with Update/Patch (handled by Update-specific regex)
            new Regex(@"^(?<title>(?![(\[]).+?(?<!\s(?:Update|Patch)))\s+v\s*\d+[\s._]\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // FitGirl/DODI repack format with Build: "Game Name Build 12345 MULTi14 FitGirl Repack"
            new Regex(@"^(?<title>(?![(\[]).+?)(?:\s+Build\s+\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Public tracker format with repack/edition info: "ELDEN RING Shadow of the Erdtree Deluxe Edition..."
            // Match title including the edition part, stop at version/DLC/repacker info
            new Regex(@"^(?<title>(?![(\[]).+?(?:Deluxe|Ultimate|Standard|Premium|Gold|Collectors?|Limited|Complete|GOTY|Game[._\-\s]?of[._\-\s]?the[._\-\s]?Year|Definitive|Anniversary|Enhanced|Remastered|Digital\s+Deluxe|Directors?[._\-\s]?Cut)[._\-\s]*Edition)(?:\s+v[\d\s._]+|\s+\d+\s+DLCs?|\s+All\s+DLCs?|\s+MULTi\d+|\s+Build\s+\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // FitGirl/repacker format with space-separated version: "Title v1 0 1 Day 1 Patch ... FitGirl Repack"
            // Title stops at first "v" followed by digit
            new Regex(@"^(?<title>(?![(\[]).+?)(?=\s+v\d).*?FitGirl\s+(?:Monkey\s+)?Repack", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // FitGirl/repacker format with Bonus metadata: "Title Bonus DLCs ... MULTi## FitGirl Repack"
            // Title stops at "Bonus" when followed by DLCs/Content and repacker
            // Requires non-bracket content after "Bonus Content/DLCs" to avoid stripping when it's part of the title name
            new Regex(@"^(?<title>(?![(\[]).+?)(?=\s+Bonus\s+(?:DLCs?|Content)\s+[^\[\(]).*?(?:FitGirl|DODI)[-_. ]?Repack", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // ElAmigos/repacker format with year: "Title YEAR MULTi##-ElAmigos"
            // Strip realistic years (1980-2049) before MULTi but keep fictional years (2050+) like "Cyberpunk 2077"
            new Regex(@"^(?<title>(?![(\[]).+?)(?=\s+(?:198\d|199\d|20[0-4]\d)\s+MULTi|\s+MULTi\d+[-\s]+(?:ElAmigos|FitGirl|DODI)).*?MULTi\d+[-\s]+(?:ElAmigos|FitGirl|DODI)", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // FitGirl/DODI repack format: "Game Name MULTi14 FitGirl Repack..." or "Game Name DODI Repack..."
            // Match title up to MULTi or repacker name
            new Regex(@"^(?<title>(?![(\[]).+?)(?:[-_. ]+(?:MULTi\d+|(?:FitGirl|DODI|XATAB|Elamigos|CorePack|KaOs)[-_. ]*Repack))", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Scene group followed by PORTABLE: "ELDEN RING NIGHTREIGN RUNE PORTABLE"
            new Regex(@"^(?<title>(?![(\[]).+?)\s+(?<releasegroup>CODEX|PLAZA|SKIDROW|CPY|EMPRESS|FLT|HOODLUM|RELOADED|PROPHET|DARKSiDERS|TiNYiSO|RUNE|HI2U|TENOKE|DELiGHT)\s+PORTABLE$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Scene release with underscore platform suffix: "Kinsfolk_Linux-bADkARMA" → "Kinsfolk Linux" (keeps platform name)
            // Note: Underscore-separated platform is kept as part of the title (converts to space)
            new Regex($@"^(?<title>(?![(\[]).+?_(?:Linux|MacOS|Mac|Win(?:dows)?|x64|x86|AMIGA))-(?<releasegroup>{SceneGroups.HyphenAlternation})$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Scene release with hyphenated group: "ELDEN RING-PLAZA" or "Game.Name-CODEX"
            // Match title up to hyphen followed by known scene group
            new Regex($@"^(?<title>(?![(\[]).+?)-(?<releasegroup>{SceneGroups.HyphenAlternation}){TrailingYearAndTagsSuffix}$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // The same for a group outside the known list: "Some.Game.Name-GROUP (2019) [Deluxe 2021]".
            // The generic GameName-GROUP fallback is near the END of the array, after the
            // year regexes, and those claim any name with a "(year)" first, leaving the
            // group in the title. So this has to sit up here; the decoration is REQUIRED
            // so a bare "Game-GROUP" still goes to the fallback unchanged, and the group
            // shapes are the fallback's own.
            new Regex(@"^(?<title>[A-Za-z0-9][A-Za-z0-9._-]*?[A-Za-z0-9])-(?<releasegroup>[A-Z]{4,}|[A-Z][a-z]+(?:[A-Z][a-z0-9]+)+|[a-z]{2,}\d+)(?=\s*[(\[])" + TrailingYearAndTagsSuffix + "$", RegexOptions.Compiled),

            // Game releases without year - match title up to known release group at END of string (must be before year patterns to keep years in game titles)
            // Scene groups: CODEX, PLAZA, SKIDROW, CPY, EMPRESS, RELOADED, etc.
            // Repackers: FitGirl, DODI, XATAB, Elamigos, etc.
            // Optional version (v20251216) and REPACK before group are stripped from title
            new Regex($@"^(?<title>(?![(\[]).+?)(?:[._]v\d+(?:[._]\d+)*)?(?:[._]REPACK)?[-_. ](?<releasegroup>{SceneGroups.HyphenAlternation}|DOGE|ALI213|3DM|STEAMPUNKS|FCKDRM|ANOMALY|VREX|FITGIRL|DODI|XATAB|ELAMIGOS|COREPACK|KAOS|MASQUERADE|STEAM[-_.]?RIP|EPIC[-_.]?RIP|P2P)(?:[-_. ]?REPACK)?(?:\.[a-z0-9]{{2,4}})?$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Russian tracker format: [DL] Title [L] [langs] (year, genre) (date) [source]
            // Example: [DL] The Witness [L] [RUS + ENG + 13 / ENG] (2016, Adventure) (21-12-2017) [GOG]
            // Example: [CD] Half-Life 2 [P] [RUS + ENG / ENG] (2004, FPS) (1.0.1.0) [Tycoon]
            // Example: [DL] Hades II (2) [P] [RUS + ENG + 13 / ENG] (2025, TPS) - the (2) is a sequel indicator to strip
            new Regex(@"^\[(?:DL|UL|SP|CD|DVD|P|L)\]\s*(?<title>[^\[\]]+?)\s*(?:\(\d+\)\s*)?(?:\[[^\]]*\]\s*)*\((?<year>(1(8|9)|20)\d{2})", RegexOptions.IgnoreCase | RegexOptions.Compiled)
        };

        // Tried after every other shape has failed.
        internal static readonly Regex[] Fallbacks = new[]
        {
            // Dot- or underscore-separated title with version and no release group, e.g.
            // "Factorio.v1.1.107.MULTi.x64" -> title="Factorio", version="1.1.107"
            // "Euro.Truck.Simulator.2.v1.50.MULTi.x64" -> title="Euro.Truck.Simulator.2"
            // Anything after the version (platform/language tags) is discarded.
            // The title must be a lazy .+? like every other regex in this array —
            // the previous [^v]?[^_.]+? class forbade dots/underscores after the
            // first character, so no multi-dot title could ever match.
            new Regex(@"^(?<title>(?![(\[]).+?)[._]v(?<version>\d+(?:[._]\d+)+)(?:[._-][^-]*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled),

            // Game release without version: GameName-GROUP (fallback for scene-style naming).
            // Accepted group shapes (all anchored to end of string):
            //   - ALL-CAPS, 4+ chars        (CODEX, EMPRESS, RUNE)
            //   - CamelCase, 2+ "word" pairs (InsaneRamZes, RazorDOX)
            //   - lowercase letters + digits (jc141)
            // The CamelCase / lowercase+digit shapes specifically avoid false
            // positives on real titles like "Half-Life" / "Whack-a-Mole" /
            // "Spider-Man" which all end in [A-Z][a-z]+ with no second cap-then-letters segment.
            new Regex(@"^(?<title>[A-Za-z0-9][A-Za-z0-9._-]*?[A-Za-z0-9])-(?<releasegroup>[A-Z]{4,}|[A-Z][a-z]+(?:[A-Z][a-z0-9]+)+|[a-z]{2,}\d+)$", RegexOptions.Compiled),

            // DLC / add-on component releases, with a wave or part number that may
            // be a RANGE, and with or without the "Unlocker" wording:
            //   "Game Name Wave 1-6 DLC Unlocker", "Game Name Wave 2-4 DLC",
            //   "Game Name DLC Unlocker"
            // The "NSW-<GROUP>" suffix such names carry on a Switch tracker is
            // stripped by the ConsoleTitleParser retry before this is reached.
            // The bare fallback below cannot do this, for two separate reasons:
            // "1-6" is none of its word shapes (its hyphen-joined word must lead
            // with a capital, not a digit), and "DLC" only ever matched there by
            // accident - as the trailing Roman-numeral group [IVXLCDM]+, since
            // D, L and C are all numerals. Matching as the Roman suffix means it
            // had to be the LAST token, which is exactly why "Wave 1 DLC" parsed
            // while "Wave 1 DLC Unlocker" returned null.
            // This is kept as its own narrow shape rather than teaching the
            // fallback's word class about all-caps tokens: that would also make
            // "<Game> NSW VENOM" match here with the dump tokens glued onto the
            // game title, instead of being normalised away by the console retry.
            // That is still true of THIS, the raw pass. Once the console retry
            // has run, the tokens are gone and the all-caps words that are left
            // are the title's own, so NormalizedFallbacks below
            // repeats both shapes with a permissive word class (#222).
            // The title body is shared with that fallback, so a name still has to
            // look like a game title to reach the DLC suffix.
            new Regex(@"^(?<title>" + BareTitleBody + @"(?:\s+" + ComponentWaveSuffix + @")?\s+" + ComponentDlcSuffix + @")$", RegexOptions.Compiled),

            // Fallback: Simple game name without any markers (e.g., "Hytale", "My Winter Car", "StarRupture")
            // Only matches if no other regex matched - must look like a proper game title
            // Requirements:
            //   - First word must start with uppercase
            //   - Subsequent words can be lowercase articles/prepositions (and, the, of, etc.)
            //   - Allows PascalCase (StarRupture), colons, dashes, commas, and apostrophes in titles
            //   - Optional trailing number/Roman numeral for sequels
            //   - Rejects all-caps, all-lowercase, and random hash strings
            // NOTE: the word separator must keep its alternatives disjoint. With
            // an optional [:,]? the first branch degenerated to \s+ (identical to
            // the last), giving 2^(word count) backtracking on long capitalized
            // titles that end up not matching — this is the last regex in the
            // array, so every otherwise-unparseable title paid that cost.
            // NOTE: the possessive suffix (?:'[a-z]+)? must be allowed on the
            // FIRST word as well as the later ones. It used to appear only in the
            // subsequent-word branch, so "Assassin's Creed" and "Kirby's Return to
            // Dream Land Deluxe" died on their first token while "Tom Clancy's
            // Rainbow Six" was fine. That mattered far beyond bare titles: a
            // console release like "[Nintendo Switch] Kirby's ... [NSP][ENG]"
            // matches no shaped regex (they all start (?![(\[])), so it falls to
            // the ConsoleTitleParser retry, which strips the decorations and hands
            // exactly such a bare title back here - and this rejection then sank
            // the whole parse. The apostrophe is kept, not stripped: CleanGameTitle
            // drops it later for matching, and the search path handles it
            // separately.
            // NOTE: " + " is a word separator too. Compilation titles join their
            // halves with it ("Super Mario 3D World + Bowser's Fury"), and without
            // the alternative the whole title was unparseable - which on the
            // release/push endpoint surfaces as a 400 "Unable to parse", because
            // DownloadDecisionMaker emits no decision at all for a pushed release
            // whose title returns null.
            // NOTE: a word may lead with digits (3D, 2D, 4X) as long as a capital
            // follows, so "Super Mario 3D World" survives, and a word may be a bare
            // number, so "Portal 2 + Portal Stories" and "Mario Kart 8 Deluxe" do
            // too. The number was previously only reachable from the trailing
            // sequel group, i.e. only as the very last token. Note that group has
            // now GIVEN UP \d{1,4} in exchange: a trailing number is just an
            // ordinary word by the rule above, and leaving it in both places would
            // make the separator ambiguous again - which is the exponential
            // backtracking described above, not a new risk.
            // NOTE: a hyphen with no surrounding spaces joins one word, it does not
            // separate two ("Half-Life", "Spider-Man", "X-Men", "Re-Volt"). That is
            // why the head of a hyphenated word is [A-Z][a-z]* with a * rather than
            // the + used everywhere else - "X" has no lowercase to give. The * is
            // only safe because at least one -segment is then REQUIRED: without that
            // the alternative would match a lone capital and swallow every token.
            // Each segment stays narrow ([A-Z][a-z]*, [a-z]+ or digits) so
            // "SOME-RELEASE-GROUP" keeps failing - "RELEASE" gets one capital and
            // then has letters left over, which is the whole point.
            // This cannot be confused with the " - " separator above, since that one
            // demands whitespace on both sides and this one forbids it, so the two
            // never compete and no new backtracking is introduced.
            new Regex(@"^(?<title>" + BareTitleBody + @"(?:\s+[IVXLCDM]+)?)$", RegexOptions.Compiled)
        };

        // The two bare-title shapes again, with the permissive word class, tried
        // ONLY after every regex above has failed AND the title handed in came
        // out of ConsoleTitleParser.Normalize / RemoveRegionMetadata (#222).
        //
        // A space-separated console release whose name holds an all-caps word -
        // "ABCD Aaaaa Bbbbb NSW-GROUPX" - matches no shaped regex, so it falls
        // to the console retry, which correctly hands the bare title back; the
        // strict fallback then threw it away, while the dotted, underscored and
        // "Update vX" forms of the same name all parsed. The all-caps exclusion
        // is there to stop "<Game> NSW VENOM" matching with the dump tokens
        // glued onto the title, and that reasoning only applies to the RAW name:
        // by the time one of these runs, those tokens are already gone.
        //
        // Appended AFTER the strict array rather than replacing it, so any name
        // that parses today keeps parsing exactly as it did; the DLC shape stays
        // ahead of the fallback here for the same reason it does there.
        internal static readonly Regex[] NormalizedFallbacks = new[]
        {
            new Regex(@"^(?<title>" + NormalizedBareTitleBody + @"(?:\s+" + ComponentWaveSuffix + @")?\s+" + ComponentDlcSuffix + @")$", RegexOptions.Compiled),
            new Regex(@"^(?<title>" + NormalizedBareTitleBody + @"(?:\s+[IVXLCDM]+)?)$", RegexOptions.Compiled)
        };

        internal static string RemoveReleaseTags(string simpleTitle)
        {
            // A Switch title id and its version groups are not part of the name.
            simpleTitle = SwitchTitleId.Pattern.Replace(simpleTitle, " ");

            simpleTitle = TagsBeforeYearRegex.Replace(simpleTitle, string.Empty);
            simpleTitle = BuildHashVersionRegex.Replace(simpleTitle, string.Empty);

            // Kiosk/store demo markers and the metadata after them, so the
            // game name underneath is what the title regexes see (#207):
            // "Game.Name.KIOSK.eShop.INTERNAL.NSW-VENOM" otherwise parsed
            // with "KIOSK eShop INTERNAL NSW" still inside the game title.
            // The content type is read off the untouched name below, which
            // is what then rejects the release.
            return ContentTypeParser.RemoveDemoBuildMetadata(simpleTitle);
        }
    }
}
