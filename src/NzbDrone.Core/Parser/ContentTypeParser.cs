using System;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// What a release name says the release IS: a whole game, an update, DLC, a
    /// season pass, or a demo.
    /// </summary>
    public static class ContentTypeParser
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(ContentTypeParser));

        // DLC-only releases (requires base game) - standalone "DLC" but NOT "All DLC", "DLC Bundle", "Includes DLC"
        private static readonly Regex DlcOnlyRegex = new (@"\b(?<dlconly>DLC[\s._-]?ONLY|ADDON[\s._-]?ONLY|EXPANSION[\s._-]?ONLY)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Standalone DLC (not part of "All DLC", "DLC Bundle", etc.). The
        // separator before DLC is part of the match, so the lookbehinds must
        // A bracketed tag counts too: GGn names add-ons "... [GameDOX] [DLC]", and
        // with only separators accepted that tag read as no marker at all (#275).
        // check for the qualifier word directly adjacent to it — with the
        // separator inside the lookbehind ("ALL[\s._-]") nothing ever matched
        // it and "Game.All.DLC" was misread as standalone DLC.
        private static readonly Regex StandaloneDlcRegex = new (@"(?<!ALL)(?<!INCLUDES?)(?<!WITH)[\s._\[(-]DLC(?:[\s._\])-]|$)(?!BUNDLE|PACK|UNLOCKER|S[\s._-])",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Season pass / DLC bundle.
        // "DLC Unlocker" belongs here: it carries several DLCs at once, and
        // StandaloneDlcRegex explicitly excludes the wording, so without this it
        // came back Unknown - which IncludesBaseGame() treats as "assume base
        // game", the wrong answer for an add-on that needs one.
        // "DLC Pack" belongs here with "DLC Bundle" and "DLC Unlocker": it is
        // several DLCs at once, and StandaloneDlcRegex explicitly excludes the
        // wording, so without it "<Title> DLC Pack 2 EUR NSW-GRP" came back
        // Unknown - which IncludesBaseGame() reads as "assume base game", so the
        // release was never base-requiring and neither prefix path in
        // ParsingService would look for its game (#212).
        private static readonly Regex SeasonPassRegex = new (@"\b(?<seasonpass>SEASON[\s._-]?PASS|DLCs?[\s._-]?(?:BUNDLE|UNLOCKER|PACK)|EXPANSION[\s._-]?PASS|CONTENT[\s._-]?PACK)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Expansion packs
        private static readonly Regex ExpansionRegex = new (@"\b(?<expansion>EXPANSION(?:[\s._-]?PACK)?|STANDALONE[\s._-]?EXPANSION)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Complete/GOTY editions (base game + all DLC)
        private static readonly Regex CompleteEditionRegex = new (@"\b(?<complete>COMPLETE[\s._-]?(?:EDITION|PACK)|DEFINITIVE[\s._-]?EDITION|ULTIMATE[\s._-]?EDITION|GOTY|GAME[\s._-]?OF[\s._-]?THE[\s._-]?YEAR|GOLD[\s._-]?EDITION|LEGENDARY[\s._-]?EDITION|PREMIUM[\s._-]?EDITION|(?:" + ReleaseContentTags.Inclusion + @"|WITH)[\s._-]*" + ReleaseContentTags.Qualifiers + @"(?:ALL)?DLC[sS]?|ALL[\s._-]?DLC[sS]?\b(?![\s._-]?(?:BUNDLE|ONLY)))\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // A language pack on its own is an add-on. One the name says comes with
        // something ("incl DLC + Language Pack", "Language Pack Included") is not.
        private static readonly Regex LanguagePackRegex = new (@"\bLANGUAGE[\s-]?PACKS?\b(?![\s\])}-]*INCL)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // What stands in front of a language pack that is only listed. Anywhere
        // after "incl" the name is a list; the other words are ordinary title
        // words, so they count only right in front of it.
        private static readonly Regex ListedLanguagePackRegex = new (@"(?:\b" + ReleaseContentTags.Inclusion + @"\b.*|(?:[+&,]|\b(?:WITH|AND|PLUS))\s*(?:(?:ALL|MULTI\d*|\d+)[\s-]*)?)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex InclusionRegex = new (@"\b" + ReleaseContentTags.Inclusion + @"\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex IncludedUpdateRegex = new (@"\b(?:UPDAT\w*|PATCH(?:ES)?|HOTFIX)\b(?![\s._-]*ONLY)(?:\s*v?\d+(?:[\s._]\d+)*)?(?:\s*(?:&|\+|,|AND\b))?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Kiosk / store-demo builds (#207). A demo is not the base game, so it
        // must never be grabbed as one - "Game.Name.KIOSK.eShop.INTERNAL.NSW-GRP"
        // was approved as a full release and imported over nothing.
        //
        // Two tiers, because some of these words are also ordinary title words:
        //
        //  * Unambiguous markers, matched anywhere in the name. Each is either a
        //    word no game is named after (KIOSK, SHAREWARE) or a compound that
        //    only a demo carries ("Store Demo", "Trial Version"). KIOSK still
        //    requires a leading delimiter so a game actually titled "Kiosk ..."
        //    is left alone.
        //  * The bare words DEMO / TRIAL / PREVIEW, which are only markers when
        //    they sit in the metadata tail: everything after them must itself be
        //    metadata (an upper-case scene/console token, "eShop", or a version),
        //    so "Demolition Inc", "Trials of Mana" and "Super Demo Derby Racing"
        //    do not match. All of it is case-insensitive on purpose - scene names
        //    use KIOSK and web/store names use "Demo" for the same build - which
        //    does leave a title whose LAST word is literally "Trial" ambiguous;
        //    that is the deliberate trade for catching title-cased demos.
        private static readonly Regex DemoBuildRegex = new (@"(?<demo>(?<=[\s._\-\[(])KIOSK|\b(?:(?:STORE|SHOP|PLAYABLE|TECH(?:NICAL)?|TIMED|KIOSK)[\s._-]?DEMO|DEMO[\s._-]?(?:BUILD|VERSION|DISC)|TRIAL[\s._-]?(?:BUILD|VERSION|EDITION)|PREVIEW[\s._-]?(?:BUILD|VERSION)|SHAREWARE))\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The bare-word tier. The tail-token vocabulary is shared with
        // ConsoleTitleParser rather than spelled twice: both tiers ask the same
        // question ("is everything after this point release metadata?"), and
        // when the two copies drifted, a mixed-case scene tag ended the run in
        // one and not the other (#212). "(?-i:...)" inside the shared constant
        // turns IgnoreCase back off for the all-caps token class alone, so
        // INTERNAL/NSW/VENOM count as metadata while a lower-case title word
        // does not.
        private static readonly Regex TrailingDemoBuildRegex = new (@"\b(?<demo>DEMO|TRIAL|PREVIEW)\b(?:[\s._-]+" + ConsoleTitleParser.MetadataTailToken + @")*[\s._-]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Update/Patch only (requires base game)
        private static readonly Regex UpdatePatchOnlyRegex = new (@"\b(?<updateonly>UPDATE[\s._-]?ONLY|PATCH[\s._-]?ONLY|(?:UPDATE|PATCH)[\s._-]?\d+[\s._-]?ONLY|HOTFIX[\s._-]?ONLY)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Real scene updates are "Game.Update.v1.2-GRP" with no "only" marker.
        // The version requirement keeps games whose titles contain the word
        // (e.g. "Patch Quest") from classifying as updates.
        private static readonly Regex VersionedUpdateRegex = new (@"\b(?:UPDATE|PATCH|HOTFIX)[\s._-]?(?:v?\d|BUILD\b)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // What a release lists is not what it is. Two spellings of that:
        //  * a group that lists dump containers joined with "+" -
        //    "Game [NSP + XCI + Update 3.0.0]", "{NSP + Update 1.0.1]",
        //    "[XCI+UPD+DLC+BK]" - which is a full dump naming its parts, so
        //    nothing in it says the release is an update or add-on;
        //  * a "+" list after a game's own name - "Game + Update v1.1 + 2 DLCs" -
        //    which bundles an update and DLC WITH the game.
        // Without this "Update 1.0.1" inside the bundle made a whole game read
        // as an update-only release (38 + 6 names in a sweep of real Switch
        // releases), and a release the library would not import over its base.
        private static readonly Regex ContainerListGroupRegex = new (@"[\[({](?=[^\[\](){}]*\b(?:NSP|NSZ|XCI|NUP)\b)(?=[^\[\](){}]*\+)[^\[\](){}]*[\])}]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex BundledAddonRegex = new (@"(?<=\+\s*)(?:v?\d[\d.]*\s*)?(?:UPDAT\w*|PATCH(?:ES)?|HOTFIX|DLCS?|LANGUAGE[\s._-]?PACKS?)\b(?:[\s._-]*v?\d[\d.]*)?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Repacker bundles are full games even when the name carries an
        // update number ("FIFA 15 Update 8 RePack от R.G. Механики",
        // "FitGirl Repack ... Day 1 Patch Build 8008283") — they must not
        // classify as update-only. The scene REPACK tag alone doesn't match:
        // "Game.Update.v1.7.REPACK-GRP" is still an update.
        private static readonly Regex FullRepackerRegex = new (@"\b(?:FitGirl|DODI|ElAmigos|CorePack|KaOs|xatab)\b|Re?Pack\s+(?:от|by|from)|Steam[-\s]?Rip",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The add-on markers that may legitimately follow a game's title in a
        // release name, anchored to the start of whatever follows the title.
        // The vocabulary is the one already used above and by the title
        // parser's DLC-component shape (GameTitlePatterns.ComponentWaveSuffix /
        // GameTitlePatterns.ComponentDlcSuffix) — this adds only the anchor, which is the
        // part that matters: an unexplained word between the game's title and
        // the marker means a DIFFERENT game whose title starts with the same
        // words, not an add-on of that game (#206).
        private static readonly Regex AddonMarkerPrefixRegex = new (
            @"^(?:" + GameTitlePatterns.ComponentWaveSuffix + @"|" + GameTitlePatterns.ComponentDlcSuffix +
            @"|UPDATE|PATCH|HOTFIX|ADDONS?|EXPANSION(?:[\s._-]?(?:PACK|PASS))?|SEASON[\s._-]?PASS|CONTENT[\s._-]?PACK|UNLOCKER|BUNDLE)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// True when the name carries a kiosk/store-demo/trial marker (#207).
        /// </summary>
        public static bool IsDemoBuild(string name)
        {
            if (name.IsNullOrWhiteSpace())
            {
                return false;
            }

            return DemoBuildRegex.IsMatch(name) || TrailingDemoBuildRegex.IsMatch(name);
        }

        /// <summary>
        /// Drop a demo/kiosk marker and everything after it, so the game title
        /// underneath can be read.
        /// </summary>
        /// <remarks>
        /// Everything following the marker is release metadata, exactly as for
        /// the bare console tokens in <see cref="ConsoleTitleParser"/>:
        /// "Game.Name.KIOSK.eShop.INTERNAL.NSW-VENOM" left "KIOSK eShop INTERNAL
        /// NSW" glued onto the parsed title. The trailing tier only matches when
        /// the rest of the name is metadata already, so nothing that carries the
        /// game name is lost. Quality, version, content type, platform and
        /// release group are all parsed from the untouched release name, so this
        /// is only ever used to feed the title regexes.
        /// Returns the input unchanged when there is no marker, or when removing
        /// it would leave nothing usable behind.
        /// </remarks>
        public static string RemoveDemoBuildMetadata(string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return title;
            }

            var match = DemoBuildRegex.Match(title);

            if (!match.Success)
            {
                match = TrailingDemoBuildRegex.Match(title);
            }

            if (!match.Success)
            {
                return title;
            }

            var markerIndex = match.Groups["demo"].Index;
            var cleaned = title.Substring(0, markerIndex).Trim(' ', '.', '_', '-');

            if (cleaned.IsNullOrWhiteSpace() || !ConsoleTitleParser.HasLetterRegex.IsMatch(cleaned))
            {
                return title;
            }

            // Put the release group back on: removing the demo metadata took it,
            // and a dotted name with no trailing group ("Super.Mario.Odyssey")
            // matches none of the title regexes.
            return ConsoleTitleParser.AppendGroup(cleaned, title, markerIndex);
        }

        /// <summary>
        /// Parse the content type from release title (DLC-only, Complete Edition, etc.)
        /// </summary>
        public static ReleaseContentType ParseContentType(string name)
        {
            if (name.IsNullOrWhiteSpace())
            {
                return ReleaseContentType.Unknown;
            }

            var normalizedName = name.Replace('_', ' ').Replace('.', ' ').Trim();

            // Kiosk/store demos outrank every other marker: a demo of a
            // complete edition is still a demo and still not the base game.
            if (IsDemoBuild(normalizedName))
            {
                Logger.Trace("Detected demo/kiosk build: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.Demo;
            }

            // Only what the release IS counts from here on, not what it lists.
            normalizedName = MaskBundledContent(normalizedName);

            // Check for update/patch only first (most specific)
            if (UpdatePatchOnlyRegex.IsMatch(normalizedName))
            {
                Logger.Trace("Detected update-only release: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.UpdateOnly;
            }

            // Versioned update without an "only" marker: "Game.Update.v1.7-RUNE".
            // Checked before the DLC patterns so "Update.v2.5.incl.DLC" stays an
            // update (it patches the base; the bundled DLC comes along).
            if (VersionedUpdateRegex.IsMatch(normalizedName) && !FullRepackerRegex.IsMatch(normalizedName))
            {
                Logger.Trace("Detected versioned update release: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.UpdateOnly;
            }

            // Before the editions: "<Game> GOTY Language Pack" is the pack.
            if (IsStandaloneLanguagePack(normalizedName))
            {
                Logger.Trace("Detected standalone language pack: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.DlcOnly;
            }

            // Check for complete/GOTY editions (base game + all DLC) - before DLC-only
            if (CompleteEditionRegex.IsMatch(normalizedName))
            {
                Logger.Trace("Detected complete edition with all DLC: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.BaseGameWithAllDlc;
            }

            // Check for season pass / DLC bundle - before DLC-only
            if (SeasonPassRegex.IsMatch(normalizedName))
            {
                Logger.Trace("Detected season pass/DLC bundle: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.SeasonPass;
            }

            // An explicit DLC marker outranks the expansion check below, because
            // a DLC's OWN NAME commonly contains a content-type word and the
            // classifier reads the whole name (#212): "<Game> <Name> Expansion
            // DLC" is a DLC release of an expansion called "<Name> Expansion",
            // not an expansion pack that happens to say DLC. The marker is the
            // release's own statement about what it carries; a word inside the
            // add-on's title is not.
            //
            // This sits BELOW the update, complete-edition and season-pass
            // tiers on purpose, and they keep their precedence: all three are
            // markers in their own right rather than name words, and each
            // describes something a bare "DLC" does not ("Update.v2.5.incl.DLC"
            // patches the base, a complete edition carries the base, and a
            // season pass carries several DLCs - #203/#204).

            // Check for DLC-only releases (explicit "DLC Only", "Addon Only", etc.)
            if (DlcOnlyRegex.IsMatch(normalizedName))
            {
                Logger.Trace("Detected DLC-only release: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.DlcOnly;
            }

            // Check for standalone DLC (just "DLC" but not part of "All DLC", "DLC Bundle", etc.)
            if (StandaloneDlcRegex.IsMatch(normalizedName))
            {
                Logger.Trace("Detected standalone DLC release: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.DlcOnly;
            }

            // Check for expansion packs
            if (ExpansionRegex.IsMatch(normalizedName))
            {
                Logger.Trace("Detected expansion pack: {0}", CleanseLogMessage.SanitizeLogParam(name));
                return ReleaseContentType.Expansion;
            }

            // Nothing in the words: a Switch dump still names its kind in its title id.
            var titleIdKind = SwitchTitleId.ParseKind(name);

            if (titleIdKind is ReleaseContentType.DlcOnly or ReleaseContentType.UpdateOnly)
            {
                Logger.Trace("Detected {0} from the Switch title id: {1}", titleIdKind, CleanseLogMessage.SanitizeLogParam(name));
                return titleIdKind;
            }

            // Default to unknown - could be base game only or undetected
            return ReleaseContentType.Unknown;
        }

        /// <summary>
        /// True when the text BEGINS with an add-on marker ("Update v1.2",
        /// "DLC Unlocker", "Wave 1 DLC", "Season Pass"). Used on what is left
        /// of a release's title after a game's title, to tell an add-on of that
        /// game from a different game whose title merely starts the same way.
        /// </summary>
        public static bool StartsWithAddonMarker(string text)
        {
            if (text.IsNullOrWhiteSpace())
            {
                return false;
            }

            var normalizedText = text.Replace('_', ' ').Replace('.', ' ').Trim();

            return AddonMarkerPrefixRegex.IsMatch(normalizedText);
        }

        /// <summary>
        /// True when a name, with its separators already turned into spaces,
        /// says it is an update or patch and nothing else. QualityParser asks
        /// too, so the Quality and ContentType channels agree on what counts as
        /// an update ("Update.Build.r35080" and "Update.22" included) - and on
        /// what does not (repacker bundles that merely mention an update).
        /// </summary>
        internal static bool NamesUpdateOnly(string normalizedName)
        {
            var updateName = MaskBundledContent(normalizedName);

            return UpdatePatchOnlyRegex.IsMatch(updateName) ||
                   ((VersionedUpdateRegex.IsMatch(updateName) || updateName.ContainsIgnoreCase("hotfix")) &&
                    !FullRepackerRegex.IsMatch(normalizedName));
        }

        private static bool IsStandaloneLanguagePack(string normalizedName)
        {
            var match = LanguagePackRegex.Match(normalizedName);

            return match.Success && !ListedLanguagePackRegex.IsMatch(normalizedName.AsSpan(0, match.Index));
        }

        /// <summary>
        /// Blank out the parts of a name that list what a release contains rather
        /// than what it is (see <see cref="ContainerListGroupRegex"/>).
        /// </summary>
        /// <remarks>
        /// A "+" or "incl" list bundles its add-ons WITH a game only when what
        /// stands before it is itself the game: "Fate/Samurai Remnant - DLC+Update"
        /// is an add-on pair, so its markers are left alone, and so is the update
        /// in "Game Update v2.5 incl DLC". After "incl" only the updates are
        /// blanked: the DLC there is what marks the game as complete.
        /// </remarks>
        private static string MaskBundledContent(string normalizedName)
        {
            // A port note says where the game came from ("(homebrew port + DLC)"),
            // not what this release adds to it.
            var masked = ContainerListGroupRegex.Replace(ConsoleTitleParser.RemovePortNote(normalizedName), " ");
            var inclusion = InclusionRegex.Match(masked);

            if (inclusion.Success && ParseContentType(masked.Substring(0, inclusion.Index)).IncludesBaseGame())
            {
                masked = string.Concat(masked.AsSpan(0, inclusion.Index), IncludedUpdateRegex.Replace(masked.Substring(inclusion.Index), " "));
            }

            var plusIndex = masked.IndexOf('+');

            if (plusIndex < 0 || !ParseContentType(masked.Substring(0, plusIndex)).IncludesBaseGame())
            {
                return masked;
            }

            return BundledAddonRegex.Replace(masked, " ");
        }
    }
}
