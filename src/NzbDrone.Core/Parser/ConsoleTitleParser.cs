using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// Strips console dump decorations off a release name so the ordinary title
    /// regexes can see the game name underneath.
    /// </summary>
    /// <remarks>
    /// The title regex array in <see cref="Parser"/> is a whitelist of known
    /// release shapes, and its terminal fallback is fully anchored and permits
    /// only letters, digits, spaces, colons, commas, hyphens and apostrophes.
    /// So a name carrying any token the whitelist does not already recognise
    /// - "[NSP]", "(Portable)", "[v0]", "NSW VENOM" - matches nothing at all and
    /// the whole parse returns null, before any platform or quality logic runs.
    ///
    /// Console scene names are almost entirely made of such tokens, so rather
    /// than enumerate them as new title shapes this normalises them away and
    /// lets the existing regexes do the work. It is only ever used as a retry
    /// after the regex array has already failed, so by construction it cannot
    /// change the result for any name that parses today.
    /// </remarks>
    public static class ConsoleTitleParser
    {
        private const string ConsoleToken = @"\b(?:NSP|NSZ|XCI|NUP|NSW|N?Switch|WiiU|Wii|3DS|CIA|WUX|WUD)\b";

        // A console named as a platform: "Nintendo Switch", "Switch 2", "Wii U".
        // The one spelling of it shared by the leading prefix and the trailing
        // phrase below, so the two cannot disagree about what counts as one.
        private const string BarePlatformName = @"(?:Nintendo[\s._-]+)?(?:N?Switch(?:[\s._-]*2)?|WiiU|Wii[\s._-]?U|3DS)";

        // The region/platform tags a console release carries between the game
        // name and the group: "Game.Name.EUR.NSW-GRP", "Game Name JPN NSW-GRP",
        // "Game.Name.USA.PROPER-GRP" (#209). Used by RemoveRegionMetadata below
        // as anchors only, not as a vocabulary of everything a scene name may
        // hold - MetadataTailToken is what absorbs the rest.
        //
        // Matched case-sensitively (the (?-i:...) group turns IgnoreCase back
        // off for this part alone): these are scene tags and always upper case,
        // whereas "Asia", "Pal" and "Chn" can be, or can start, an ordinary
        // title word. That is also why only 3-letter-and-longer codes are
        // listed and "US"/"EU"/"JP" are not.
        //
        // NSW is the dangerous one - in real release names it is overwhelmingly
        // "New South Wales" - so it is NOT trusted as a bare word anywhere. It
        // is safe here only because of the anchoring: the token has to sit in
        // the metadata TAIL, i.e. everything between it and the end of the name
        // must itself be metadata. "Highway Patrol NSW Australia Simulator"
        // does not qualify; "Game.Name.NSW-VENOM" does. This is the same
        // discriminator ContentTypeParser's trailing demo tier already uses for the
        // bare words DEMO/TRIAL/PREVIEW.
        //
        // The scene tags PROPER, REPACK and the like anchor too, but only in
        // front of a Switch dump token: "Game PROPER NSW-GRP" carries no region
        // or platform tag before the dump token, whereas on a PC scene name the
        // same word is not a console tag at all.
        private const string RegionPlatformToken =
            @"(?-i:EUR|USA|JPN|JAP|ASIA|KOR|CHN|TWN|HKG|LATAM|PAL|NTSC(?:[._-]?[UJC])?|NSW|NSP|NSZ|XCI|NUP|WUX|WUD|CIA|PS[1-5]|PSX|PSP|PSV(?:ITA)?|XBOX(?:360|ONE)?|X360|WIIU?|WiiU|3DS|NDS|GBA|" +
            @"(?:PROPER|REPACK|RERIP|INTERNAL|READNFO|NFOFIX|DIRFIX|SAMPLEFIX)(?=[\s._-]+(?:NSW|NSP|NSZ|XCI|NUP)\b))";

        // The scene tags that are conventionally written in MIXED case, so the
        // all-caps rule below cannot see them: "iNTERNAL", "MULTi5", "MULTi",
        // "READNFO", "eShop". Spelled out as a closed whitelist and matched
        // case-insensitively (the enclosing regexes all set IgnoreCase), rather
        // than loosening the all-caps rule to "any casing" - that rule is the
        // only thing stopping an ordinary lower-case title word from counting
        // as metadata.
        //
        // Before this list, a mixed-case tag ended the metadata run, the
        // anchored tail regex failed at the first region token and matched only
        // a later one, and the earlier region tag stayed glued to the title:
        // "<Title> DLC Pack 2 EUR MULTi5 NSW-GRP" stripped only from "NSW" and
        // parsed as a game called "<Title> DLC Pack 2 EUR MULTi5" (#212).
        // The all-caps spellings (INTERNAL, READNFO, PROPER, REPACK, DLC,
        // UPDATE) already qualified via the all-caps rule and are listed only
        // where a mixed-case form exists.
        private const string MixedCaseSceneTag =
            @"(?:iNT|INTERNAL|MULTi(?:LANGUAGE)?[._-]?\d*|MULTI[._-]?\d*|READNFO|NFOFIX|DIRFIX|SAMPLEFIX|RERIP|PROPER|REPACK|eShop)";

        // One token of release metadata: an all-caps scene/console token
        // (upper case only, so a lower-case title word does not qualify), a
        // known mixed-case scene tag, a store/container name, or a version.
        // Shared with ContentTypeParser's trailing demo tier, which needs the same
        // "everything after this point is metadata" test (#207).
        internal const string MetadataTailToken =
            @"(?:(?-i:[A-Z][A-Z0-9]*)|" + MixedCaseSceneTag + @"|nsp|nsz|xci|nup|wux|wud|cia|rar|zip|7z|v?\d[\w.]*)";

        // What a scene name carries after its anchor, up to the tracker decoration:
        // metadata tokens, then the group that released it, then more tokens.
        // The group is written "-GRP" or, in mixed case with at least two capitals
        // ("BigBlueBox", "LiGHTFORCE"), spaced off a dump token - "NSW BigBlueBox".
        // The two-capital shape is what stops an ordinary word from reading as a
        // group ("NSW Australia"), and it is only taken straight after a dump
        // token. Tokens may follow the group: "NSW-BigBlueBox PROPER".
        private const string SceneTail =
            @"(?:[\s._-]+" + MetadataTailToken + @")*" +
            @"(?:(?:(?:-[A-Za-z0-9_]{2,})+|(?<=\b(?:NSW|NSP|NSZ|XCI|NUP))[\s._]+(?-i:[A-Z][a-z0-9]*[A-Z][A-Za-z0-9]*))" +
            @"(?:[\s._-]+" + MetadataTailToken + @")*)?";

        // The "(2021) [Switch / Multi-Language / USA, Europe / ROM]" a tracker
        // appends after the scene name. It is bracketed tracker metadata, not
        // part of the tail, but it sits between the tag and the end of the name,
        // so without allowing for it the strip never fired on such a name and
        // the tag stayed in the title ("Game.Name.NSW-GRP (2021) [...]", #288).
        // The year it holds is how the release is gated against the game, so
        // RemoveRegionMetadata hands it back.
        private const string TrackerDecoration = @"(?:\s*(?:\[[^\]]*\]|\([^)]*\)))*";

        // One bracketed, parenthesised or braced tag group. A brace closed by a
        // bracket is not a typo of this pattern: "{NSP + Update 1.0.1]" is how a
        // real release is written.
        private const string TagGroup = @"(?:\[[^\[\]]*\]|\([^()]*\)|\{[^{}\[\]]*[}\]])";

        // "(homebrew port)", "(homebrew port XBOX 360)", "(homebrew XBOX 360 port)",
        // "(port from NSW2 Ounce2NX)": a note on where the release came from. What
        // it names is the game's SOURCE - the console the homebrew was ported from
        // or the tool that ported it - so none of it says what the release is, or
        // what it is for.
        private const string PortNote = @"[\[(][^\[\]()]*\bport(?:s|ed)?\b[^\[\]()]*[\])]";

        // Leading platform prefix: "[Switch NSP] Game Name", "[NSW] Game Name".
        // A prefix moves the start of the title, which no existing regex allows
        // for - they all pin the title to the start of the string.
        // Same nesting rule as TrailingGroupRegex below: the bracket form stops
        // only at "]" and the paren form only at ")", so "[Switch (NSP)]" is one
        // prefix rather than a group that ends early and leaves a stray "]".
        private static readonly Regex LeadingConsolePrefixRegex = new Regex(
            @"^\s*(?:\[[^\]]*" + ConsoleToken + @"[^\]]*\]|\([^)]*" + ConsoleToken + @"[^)]*\))\s*",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The other things a console release puts in front of the game name,
        // none of which is part of it:
        //  * the console's own catalogue code, "[HAC-P-AQENA(JPN)]Title" (HAC is
        //    Switch, BEE Switch 2, WUP Wii U, CTR/KTR 3DS, RVL Wii, TWL/NTR DS;
        //    P is a retail package, then the product id and a region), with the
        //    space-separated spelling "[HAC P AWN6A(JPN)]" also seen;
        //  * an emptied bracket, "[ ] Title", left where a tracker blanked a tag;
        //  * the scene group "3DMGAME-Title" / "3DMGAME Title", which sits in
        //    front of the name instead of behind it.
        // The code is matched case-sensitively so that "[abc d efgh]" is not one.
        // A publisher's own product code stands there too on Japanese dumps
        // ("[KTGS-S0430]", "[INTI-0005]", "[BNEI-00065]").
        private static readonly Regex LeadingTagRegex = new Regex(
            @"^\s*(?:\[\s*\]|\[(?-i:(?:HAC|BEE|WUP|CTR|KTR|RVL|TWL|NTR)[\s-][A-Z][\s-][A-Z0-9~]{4,8}(?:\([A-Za-z]{2,4}\))?|[A-Z]{3,5}-[A-Z]?\d{4,5})\]|3DMGAME[\s._-]+)\s*",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // One trailing bracketed or parenthesised group: "[NSP]", "(Base Game)",
        // "[01004D300C5AE000]", "[v0]", "[1.1.0]", "[US]", "[sakura]".
        // Content is deliberately not enumerated: at this point the name has
        // already failed to parse, so an unrecognised trailing group is a tag.
        // NOTE: each alternative excludes only its OWN delimiters, so a bracket
        // group may carry parens inside it and vice versa: "[RUS (Mod.)/ENG]" is
        // one tag, not three tokens. The previous single form excluded all four
        // characters from the content, which meant one nested "(" made the group
        // unmatchable - nothing was stripped, the retry gave up, and the release
        // parsed to nothing at all.
        private static readonly Regex TrailingGroupRegex = new Regex(
            @"(?:\[[^\[\]]*\]|\([^()]*\))\s*$",
            RegexOptions.Compiled);

        // A trailing bare container or dump token. Prowlarr/TorrentDownload
        // normalise the extension separator to whitespace, so a real grab reads
        // "... [v0] nsp" rather than "....nsp".
        private static readonly Regex TrailingContainerTokenRegex = new Regex(
            @"[\s._-]+(?:nsp|nsz|xci|nup|wux|wud|cia|rar|zip|7z|part\d+)\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // A bare Switch or Switch 2 dump token mid-name means everything from there on is
        // release metadata: "Kirby and the Forgotten Land NSW VENOM".
        // "Switch" itself is excluded - it is a real word in real game names
        // ("Nintendo Switch Sports"), and titles carrying it already parse.
        private static readonly Regex BareConsoleTokenRegex = new Regex(
            @"[\s._-]+(?:NSW|NSP|NSZ|XCI|NUP)\b.*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Any letter, in any script: a name written entirely in Japanese is still a
        // name, and "nothing usable left" has to mean no letters at all.
        internal static readonly Regex HasLetterRegex = new Regex(@"\p{L}", RegexOptions.Compiled);

        // The whole run of tag groups at the end of a name, with the bare container
        // and archive words a tracker leaves between and after them:
        // "[0100965017338000][v0][US](Dumped) xci rar", "[USA][NSP + XCI + DLCs]",
        // "(Switch XCI) (Clean Rip)". Leftmost, so it starts at the first group of
        // the run.
        private static readonly Regex TrailingTagRunRegex = new Regex(
            @"(?:[\s._-]*" + TagGroup + @"|[\s._-]+(?:nsp|nsz|xci|nup|rar|zip|7z|part\d+)\b)+[\s._-]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // What makes such a run a console dump's and not the game's own: a dump
        // container, a title id, or the platform alone in its brackets. Without
        // one the run may be anything ("[Special Edition] (2021)").
        private static readonly Regex TagRunMarkerRegex = new Regex(
            @"\b(?:NSP|NSZ|XCI|NUP)\b|[\[(]\s*(?:Nintendo\s+)?(?:N?Switch(?:[\s._-]*2)?|NSW2?)\s*[\])]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex YearGroupRegex = new Regex(@"[\[(](?:19|20)\d{2}[\])]", RegexOptions.Compiled);

        // "Game + Update 1.0.1", "Game + 1.6.0 Update", "Game + 76 DLCs": the
        // add-ons a bundle lists after the game. Only ever after a "+", so
        // "Mario + Rabbids Kingdom Battle" is not touched.
        private static readonly Regex TrailingBundleElementRegex = new Regex(
            @"[\s._]*\+[\s._]*(?:v?\d[\d.]*[\s._]*)?(?:Updat\w*|Patch(?:es)?|DLCs?|Language[\s._]+Packs?)\b(?:[\s._]*v?\d[\d.]*)?(?:[\s._]*[\[(]v?[\d.]+[\])])*[\s._]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex PortNoteRegex = new Regex(PortNote, RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TrailingPortNoteRegex = new Regex(
            @"[\s._]*" + PortNote + @"[\s._]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex UnderscoreRegex = new Regex(@"_+", RegexOptions.Compiled);

        // A console dump token and nothing but metadata after it: the container
        // extension of a bare file name, or the NSW/NSP tag of a scene name with
        // its group. The same test RemoveRegionMetadata applies, narrowed to the
        // tokens that mean Switch (or another dumped console) outright.
        private static readonly Regex ConsoleTailRegex = new Regex(
            @"(?<=[\s._-])(?:NSW|NSP|NSZ|XCI|NUP|WUX|WUD|CIA)\b" + SceneTail + @"[\s._-]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The NSW tag of a Switch scene name, read as a platform: NSW in capitals and
        // nothing but release metadata after it, the same anchoring discipline as the
        // region strip. "Splatoon.2.USA.NSW-BigBlueBox" and "Quest Hunter NSW TRB"
        // qualify; "NSW vs QLD" and "Orange NSW The Hatchs" do not.
        private static readonly Regex SwitchSceneTailRegex = new Regex(
            @"(?<=[\s._-])(?-i:NSW)\b" + SceneTail + @"[\s._-]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // What a video release carries and a console dump never does. A rugby match
        // or a TV episode can end in "NSW" and then in nothing but metadata
        // ("NSW 1080p HDTV x264-GRP", "S09E05 -Stroud-NSW"), and a video can carry
        // "(SWITCH)" as the name of a studio.
        private static readonly Regex VideoReleaseRegex = new Regex(
            @"\bS\d{1,3}E\d{1,3}\b|\b(?:HDTV|PDTV|WEB[\s._-]?DL|WEB[\s._-]?Rip|BluRay|BDRip|DVDRip|XviD|HEVC)\b|\b[xh][\s._]?26[45]\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex DottedWordsRegex = new Regex(@"^[^.\s]+(?:\.[^.\s]+)+$", RegexOptions.Compiled);

        // A BARE leading console-platform prefix: "Nintendo Switch Hollow Knight
        // NSZ RUS Multi9". Unlike the bracketed prefix above this is NOT safe to
        // remove - "Nintendo Switch Sports" and "Nintendo Switch Sports Club"
        // are real games, and "Switch" is an ordinary word - so it is used only
        // as a VETO on the region strip, never as a replacement. See the note on
        // RemoveRegionMetadata.
        private static readonly Regex LeadingBarePlatformPrefixRegex = new Regex(
            @"^" + BarePlatformName + @"[\s._-]+\S",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The mirror of the prefix above: the platform a release is FOR, said
        // after the name instead of before it. "Metroid Dread - Nintendo Switch",
        // "Super Smash Bros Ultimate for Nintendo Switch", "Blur (...) for Nintendo
        // Switch", "Angry Birds Trilogy Switch port", "Game Name Nintendo Switch 2".
        // Each form names the platform outright, so none of them can be a word of
        // the title:
        //  * a dash, so "Nintendo Switch Sports - Nintendo Switch" loses only the
        //    last phrase (the regex is anchored to the end and a name is reduced
        //    one phrase at a time);
        //  * "for" / "on" in front of it;
        //  * "Nintendo Switch" at the very end, which is not a title ending ("Nintendo
        //    Switch Online" and "Nintendo Switch Sports" both end in another word);
        //  * "Switch port", "Switch 1 port", with the porting tool it may name.
        // A bare trailing "Switch" is NOT here: "Kill Switch" and "Circle Switch"
        // are titles. "Nintendo Switch 2 Edition" is not matched either, because
        // the platform has to be the last thing in the name.
        private static readonly Regex TrailingPlatformPhraseRegex = new Regex(
            @"(?:[\s._]+[-\u2013\u2014][\s._]*" + BarePlatformName +
            @"|[\s._]+(?:for|on)[\s._]+(?:the[\s._]+)?" + BarePlatformName +
            @"|[\s._]+Nintendo[\s._]+N?Switch(?:[\s._-]*2)?" +
            @"|[\s._]+Switch(?:[\s._]+1)?[\s._]+port(?:[\s._]+with[\s._]+\S+)?)[\s._]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The anchor tokens that are ALSO the terminator of the title regex
        // array's "Nintendo Switch <Title> NSP RUS Multi10" shape, and so are
        // the only ones whose removal can break it. Region tags proper (EUR,
        // NSW, JPN) are not terminators there, which is why the veto below is
        // restricted to these container tokens: "Nintendo Switch Sports EUR
        // NSW-GRP" anchors on EUR, keeps its strip, and still parses. NUP is
        // the Switch 2 container and terminates that shape just as NSP does,
        // so it is vetoed the same way.
        private static readonly Regex DumpTokenAnchorRegex = new Regex(
            @"^(?:NSP|NSZ|XCI|NUP)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly char[] EdgeTrim = { ' ', '.', '_', '-' };

        // The anchor token, then metadata all the way to the end of the name.
        // The optional trailing "-Group" is spelled separately because a mixed
        // case group name ("LiGHTFORCE") is not an all-caps tail token.
        private static readonly Regex TrailingRegionMetadataRegex = new Regex(
            @"(?<=[\s._-])(?<region>" + RegionPlatformToken + @")\b" + SceneTail + @"(?<deco>" + TrackerDecoration + @")[\s._-]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Token boundaries inside a metadata tail. "-" is deliberately NOT a
        // separator here: it is part of the "NTSC-U" / "NTSC-J" region spelling,
        // and splitting there would leave an ambiguous bare "NTSC". Tokens that
        // still carry a "-GROUP" suffix are handled by retrying their hyphen
        // parts in ParseRegions.
        private static readonly Regex TailSeparatorRegex = new Regex(
            @"[\s._/]+",
            RegexOptions.Compiled);

        // The "-GROUP" suffix of a scene name, searched from the anchor onwards.
        private static readonly Regex TrailingGroupNameRegex = new Regex(
            @"-(?<group>[A-Za-z0-9]{2,})\s*$",
            RegexOptions.Compiled);

        /// <summary>
        /// Drop a trailing region/platform tag and the metadata after it, so the
        /// game name underneath is what the title regexes see.
        /// </summary>
        /// <remarks>
        /// Unlike <see cref="Normalize"/> this is NOT a post-failure retry: a
        /// name like "Game.Name.EUR.NSW-GRP" parses perfectly well today, just
        /// with "EUR NSW" still glued onto the game title, so nothing ever fails
        /// and no retry fires (#209). The caller therefore tries the stripped
        /// name FIRST and falls back to the untouched one when the stripped name
        /// parses to nothing, which is what bounds the risk of stripping early.
        /// Quality, version, content type, platform and release group are all
        /// read off the full release name, so this only ever feeds the title
        /// regexes.
        /// </remarks>
        /// <returns>The cleaned name, or null when there is no such tag.</returns>
        public static string RemoveRegionMetadata(string title)
        {
            return RemoveRegionTail(title, true);
        }

        // A name cut short of its tags, with the "-GROUP" that went with them put
        // back, for the title regexes that need one.
        internal static string AppendGroup(string cleaned, string name, int searchFrom)
        {
            var groupMatch = TrailingGroupNameRegex.Match(name, searchFrom);

            return groupMatch.Success ? cleaned + "-" + groupMatch.Groups["group"].Value : cleaned;
        }

        // The strip itself. A dot-separated name loses its "-GROUP" with the tag,
        // which the dotted title regexes need back when the cleaned name goes to
        // them directly (restoreGroup); Normalize turns such a name into words and
        // has no use for it.
        private static string RemoveRegionTail(string title, bool restoreGroup)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return null;
            }

            var match = TrailingRegionMetadataRegex.Match(title);

            if (!match.Success)
            {
                return null;
            }

            var anchorIndex = match.Groups["region"].Index;

            // The name may also carry what a console release puts in FRONT of it,
            // and the title regexes read that as part of the title.
            var cleaned = LeadingTagRegex.Replace(title.Substring(0, anchorIndex), string.Empty).Trim(EdgeTrim);

            if (cleaned.IsNullOrWhiteSpace() || !HasLetterRegex.IsMatch(cleaned) || cleaned == title.Trim(EdgeTrim))
            {
                return null;
            }

            // Leave a name that leads with a bare console-platform prefix alone.
            // The title regex array has a dedicated shape for these ("Nintendo
            // Switch <Title> NSP RUS Multi10") and it is TERMINATED by the very
            // NSP/NSZ/XCI/NUP token this method anchors on, so stripping the tail
            // first takes the terminator away: the shape stops matching, the
            // bare-title fallback picks the name up instead, and the platform
            // prefix ends up inside the parsed title. Since the untouched name
            // parses correctly and the stripped one parses WRONGLY - rather than
            // not at all - the caller's "fall back when the stripped name parses
            // to nothing" rule cannot catch it, so the veto has to be here.
            //
            // The prefix is not removed instead, because it cannot be: "Nintendo
            // Switch Sports" is a real game and dropping its first two words
            // would leave "Sports".
            var anchorIsDump = DumpTokenAnchorRegex.IsMatch(match.Groups["region"].Value);

            if (anchorIsDump && LeadingBarePlatformPrefixRegex.IsMatch(cleaned))
            {
                return null;
            }

            // What the dump's own tags left between the name and the anchor is not
            // part of the name either: "Game (World) (En Ja Fr) (Rev 2) xci" anchors
            // on the xci, and "Game - Nintendo Switch NSP" on the NSP. The container
            // was the marker that made those groups a dump's, so it counts here.
            cleaned = RemoveTrailingTagRun(cleaned, anchorIsDump) ?? cleaned;
            cleaned = Shorten(cleaned, TrailingPlatformPhraseRegex.Replace(cleaned, string.Empty));

            // The tracker decoration after the tag (see TrackerDecoration) carries
            // the release year, so it goes back on the end of the cleaned name.
            var decoration = match.Groups["deco"].Value;
            var tail = match.Groups["deco"].Length > 0 ? title.Substring(0, match.Groups["deco"].Index) : title;

            // A dot-separated name needs its group back: "Super.Mario.Odyssey"
            // with no trailing group matches none of the title regexes, so
            // dropping it turns the whole parse into null. A space-separated
            // name is the other way round - "Super Mario Odyssey" is read by the
            // bare-title fallback, and "Super Mario Odyssey-VENOM" is not - so
            // there the group stays off.
            if (cleaned.Contains(' ') || !restoreGroup)
            {
                return cleaned + decoration;
            }

            return AppendGroup(cleaned, tail, anchorIndex) + decoration;
        }

        /// <summary>
        /// Whether a release name ends in the NSW tag of a Switch scene release.
        /// </summary>
        /// <remarks>
        /// NSW is overwhelmingly "New South Wales" in real release names, so the bare
        /// word proves nothing: it counts only as the start of a metadata tail (see
        /// <see cref="RegionPlatformToken"/>), on a name that is not a video release.
        /// </remarks>
        public static bool HasSwitchSceneTail(string title)
        {
            return !title.IsNullOrWhiteSpace() &&
                   SwitchSceneTailRegex.IsMatch(title) &&
                   !IsVideoRelease(title);
        }

        /// <summary>
        /// Whether a release name carries what a video release has and a console
        /// dump never does: an episode number, a video source or codec.
        /// </summary>
        public static bool IsVideoRelease(string title)
        {
            return !title.IsNullOrWhiteSpace() && VideoReleaseRegex.IsMatch(title);
        }

        /// <summary>
        /// Blank out the port notes of a release name: "Forza Horizon (homebrew
        /// port XBOX 360) for Nintendo Switch [NSP]" reads "Forza Horizon  for
        /// Nintendo Switch [NSP]".
        /// </summary>
        /// <remarks>
        /// A port note names where the game came FROM, so the platform inside it
        /// is the source and not the target, and a word such as "DLC" in it is
        /// part of the description and not the content type. The readers of those
        /// two ask for the name without it.
        /// </remarks>
        /// <returns>The name without its port notes, unchanged when it has none.</returns>
        public static string RemovePortNote(string title)
        {
            return title.IsNullOrWhiteSpace() ? title : PortNoteRegex.Replace(title, " ");
        }

        /// <summary>
        /// Drop the platform a release says it is FOR, when it says so after the
        /// name: "Metroid Dread - Nintendo Switch".
        /// </summary>
        /// <remarks>
        /// The same kind of first-try strip as <see cref="RemoveRegionMetadata"/>,
        /// and for the same reason: such a name does not fail to parse, it parses
        /// with the phrase still glued onto the game title ("Metroid Dread -
        /// Nintendo Switch"), so the console retry in <see cref="Normalize"/> never
        /// fires. The phrase is the very one <see cref="Reduce"/> removes, so a name
        /// reads the same whichever way it gets here. The caller falls back to the
        /// untouched name when the stripped one parses to nothing.
        /// </remarks>
        /// <returns>The cleaned name, or null when it carries no such phrase.</returns>
        public static string RemoveTrailingTags(string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return null;
            }

            var current = title.TrimEnd(EdgeTrim);
            var stripped = false;
            var containerStripped = false;
            string previous;

            do
            {
                previous = current;

                // A bare container token ("Game - Nintendo Switch nsp") is not a
                // tag worth reporting on its own, but it hides the phrase behind it,
                // and it is the marker that makes the groups before it a dump's:
                // "Game (World) (En Ja Fr) (Rev 2) xci".
                var withoutContainer = Shorten(current, TrailingContainerTokenRegex.Replace(current, string.Empty));

                containerStripped = containerStripped || withoutContainer != current;
                current = withoutContainer;

                var withoutRun = RemoveTrailingTagRun(current, containerStripped);

                if (withoutRun != null && withoutRun != current)
                {
                    stripped = true;
                    current = withoutRun;
                }

                var withoutPhrase = Shorten(current, TrailingPlatformPhraseRegex.Replace(current, string.Empty));

                if (withoutPhrase != current)
                {
                    stripped = true;
                    current = withoutPhrase;
                }

                // A port note ("Game (homebrew port + Update 1.2)") is read by the
                // title regexes as the game's own parenthetical: its "+" and its
                // update number are what they would anchor on.
                var withoutPortNote = Shorten(current, TrailingPortNoteRegex.Replace(current, string.Empty));

                if (withoutPortNote != current)
                {
                    stripped = true;
                    current = withoutPortNote;
                }

                // The add-ons a bundle lists are only reached once the dump tags
                // after them are off, and are not a reason to strip by themselves.
                current = Shorten(current, TrailingBundleElementRegex.Replace(current, string.Empty));
            }
            while (current != previous);

            return stripped ? current : null;
        }

        /// <summary>
        /// The regional editions named in a release/scene name, normalised.
        /// </summary>
        /// <remarks>
        /// A regional edition is its own build with its own title ID, so an
        /// update or DLC for one cannot be applied to another (#213). Only the
        /// REGION codes count here: <see cref="RegionPlatformToken"/> also holds
        /// platform and container tokens (NSW, NSP, XCI, ...) which say nothing
        /// about the edition, and treating "Game.Name.NSW-GRP" as region "NSW"
        /// would make every such release mismatch every other one.
        ///
        /// Anchoring is the same discipline RemoveRegionMetadata uses, and for
        /// the same reason: a bare upper-case word is only metadata when
        /// everything between it and the end of the name is also metadata. That
        /// is what keeps a title word from being read as a region. The codes are
        /// matched case-sensitively, so "Asia" and "Pal" in an ordinary title do
        /// not qualify.
        ///
        /// Several codes can appear at once ("Game.USA.EUR.NSW-GRP",
        /// multi-region dumps), so this returns a set and callers compare sets:
        /// an empty set means "no explicit edition", which must never be treated
        /// as a mismatch - most titles are a single worldwide edition and a
        /// false reject there is worse than the bug being fixed.
        /// </remarks>
        /// <returns>
        /// The distinct normalised region codes, empty when the name carries no
        /// explicit region.
        /// </returns>
        public static HashSet<string> ParseRegions(string title)
        {
            var regions = new HashSet<string>(StringComparer.Ordinal);

            if (title.IsNullOrWhiteSpace())
            {
                return regions;
            }

            // The anchor proves that everything from the left-most region token
            // to the end of the name is metadata, so every token in that tail can
            // be read directly - no second anchoring pass, and no risk of
            // reaching back into the game name.
            var match = TrailingRegionMetadataRegex.Match(title);

            if (!match.Success)
            {
                return regions;
            }

            // Stop at the tracker decoration: its words are not region tags.
            var tailEnd = match.Groups["deco"].Length > 0 ? match.Groups["deco"].Index : title.Length;
            var tail = title.Substring(match.Groups["region"].Index, tailEnd - match.Groups["region"].Index);

            foreach (var token in TailSeparatorRegex.Split(tail))
            {
                var normalised = NormalizeRegion(token);

                if (normalised != null)
                {
                    regions.Add(normalised);
                    continue;
                }

                // "EUR-VENOM": the region is the token's first hyphen part, and
                // the group name is the rest. Retried only when the whole token
                // is not itself a region, so "NTSC-U" is never split.
                if (!token.Contains('-'))
                {
                    continue;
                }

                foreach (var part in token.Split('-'))
                {
                    var partRegion = NormalizeRegion(part);

                    if (partRegion != null)
                    {
                        regions.Add(partRegion);
                    }
                }
            }

            return regions;
        }

        /// <summary>
        /// Fold a region token onto one canonical code, or null when the token is
        /// a platform/container tag or is too ambiguous to compare.
        /// </summary>
        /// <remarks>
        /// The aliases exist so that two spellings of the same edition do not
        /// read as a mismatch: JAP is JPN, and the NTSC-x forms name the same
        /// three regions as USA/JPN/CHN. PAL is folded onto EUR because a PAL
        /// dump of a Switch/Wii U title IS the European edition - keeping them
        /// apart would reject a legitimate "PAL" update for an "EUR" base.
        ///
        /// A bare NTSC is deliberately dropped rather than guessed: it covers
        /// USA, JPN and more, so mapping it anywhere invents a mismatch.
        /// </remarks>
        public static string NormalizeRegion(string token)
        {
            if (token.IsNullOrWhiteSpace())
            {
                return null;
            }

            // Scene region codes are always upper case; the lower-case spellings
            // are ordinary words ("Asia", "Pal", "Kor"). Checked here rather than
            // relied on from the tail anchor so a caller passing a raw token
            // cannot widen it.
            if (token != token.ToUpperInvariant())
            {
                return null;
            }

            var bare = token.Replace(".", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);

            switch (bare)
            {
                case "EUR":
                case "PAL":
                    return "EUR";
                case "USA":
                case "NTSCU":
                    return "USA";
                case "JPN":
                case "JAP":
                case "NTSCJ":
                    return "JPN";
                case "CHN":
                case "NTSCC":
                    return "CHN";
                case "ASIA":
                case "KOR":
                case "TWN":
                case "HKG":
                case "LATAM":
                    return bare;
                default:

                    // Platform and container tokens (NSW, NSP, NSZ, XCI, NUP, WUX,
                    // WUD, CIA) and a bare NTSC land here on purpose.
                    return null;
            }
        }

        /// <summary>
        /// Remove console dump decorations from a release name.
        /// </summary>
        /// <param name="title">The release name that failed to parse.</param>
        /// <returns>
        /// The cleaned name, or null if nothing was removed or if removing
        /// everything would leave nothing usable behind. Returning null when
        /// unchanged is what bounds the retry in <see cref="Parser"/>.
        /// </returns>
        public static string Normalize(string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return null;
            }

            var original = title.Trim();
            var current = LeadingConsolePrefixRegex.Replace(original, string.Empty);
            current = LeadingTagRegex.Replace(current, string.Empty);

            string previous;

            do
            {
                previous = current;
                current = Reduce(current);
            }
            while (current != previous);

            // Underscores stand in for spaces in a file name ("Super_Mario.xci",
            // "Mario_Kart_8_Deluxe_v002_NSW-HR.xci"), and a name whose words are
            // joined by dots has no spaces at all ("Mario.Tennis.Aces.xci",
            // "3DMGAME-Super.Mario.Odyssey.NSW" once the NSW tag is off it): the
            // dotted title regexes want a trailing "-GROUP" such a name no longer
            // has, and the fallback only knows spaces. Done last, so the
            // reductions above - which treat "_" and "." as separators already -
            // see the name as it was written.
            //
            // Only for a name that carries a console marker. A dotted or
            // underscored name that failed to parse is otherwise a hash or a
            // file name ("Backup_slsgdgfcs") and must stay unparsed. A name that
            // kept a space is left alone, so "Game Name v1.0.2" keeps its version.
            if (HasConsoleMarker(original))
            {
                current = UnderscoreRegex.Replace(current, " ");

                if (current.IndexOf(' ') < 0 && DottedWordsRegex.IsMatch(current))
                {
                    current = current.Replace('.', ' ');
                }
            }

            current = current.Trim(EdgeTrim);

            if (current.IsNullOrWhiteSpace() || !HasLetterRegex.IsMatch(current) || current == original)
            {
                return null;
            }

            return current;
        }

        private static string Reduce(string value)
        {
            var current = value.TrimEnd(EdgeTrim);

            // The whole scene tail first, so the region and scene tags in front of
            // the platform tag go with it: "Splatoon 2 EUR NSW BigBlueBox" is
            // "Splatoon 2", and the bare-token strip below would leave the "EUR".
            current = RemoveRegionTail(current, false) ?? current;
            current = Shorten(current, TrailingContainerTokenRegex.Replace(current, string.Empty));
            current = Shorten(current, TrailingGroupRegex.Replace(current, string.Empty));
            current = Shorten(current, TrailingPlatformPhraseRegex.Replace(current, string.Empty));
            current = Shorten(current, TrailingBundleElementRegex.Replace(current, string.Empty));
            current = Shorten(current, BareConsoleTokenRegex.Replace(current, string.Empty));

            return current;
        }

        // Whether a release name says it is a console dump at all: a dump container
        // or the platform in brackets, a console tail (the NSW/NSP tag and nothing
        // but metadata after it, or a container extension), a title id, or a prefix
        // only a console release carries (a catalogue code, a scene group).
        private static bool HasConsoleMarker(string name)
        {
            return ConsoleTailRegex.IsMatch(name) ||
                   TagRunMarkerRegex.IsMatch(name) ||
                   SwitchTitleId.Pattern.IsMatch(name) ||
                   LeadingTagRegex.IsMatch(name);
        }

        // The trailing run of tag groups, when it is a console dump's, off the end
        // of the name. The year group in it is the one thing that belongs to the
        // game, so it goes back: the year regexes read it, and the gate that
        // matches a release to a game by year needs it. A run needs a marker of its
        // own to be a dump's, unless the caller has already taken a dump container
        // off the end of the name (isDump).
        private static string RemoveTrailingTagRun(string value, bool isDump = false)
        {
            var run = TrailingTagRunRegex.Match(value);

            if (!run.Success || (!isDump && !TagRunMarkerRegex.IsMatch(run.Value) && !SwitchTitleId.Pattern.IsMatch(run.Value)))
            {
                return null;
            }

            var head = value.Substring(0, run.Index).TrimEnd(EdgeTrim);

            if (head.Length == 0 || !HasLetterRegex.IsMatch(head))
            {
                return null;
            }

            var year = YearGroupRegex.Match(run.Value);

            return year.Success ? head + " " + year.Value : head;
        }

        // Only accept a reduction that leaves a usable name behind, so a release
        // that is nothing but tags does not collapse to an empty string.
        private static string Shorten(string current, string candidate)
        {
            var trimmed = candidate.TrimEnd(EdgeTrim);

            if (trimmed.Length == 0 || !HasLetterRegex.IsMatch(trimmed))
            {
                return current;
            }

            return trimmed;
        }
    }
}
