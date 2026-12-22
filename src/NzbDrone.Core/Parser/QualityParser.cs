using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Parser
{
    public class QualityParser
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(QualityParser));

        // Scene groups - most common game scene release groups
        private static readonly Regex SceneGroupRegex = new (@"\b(?<scene>CODEX|PLAZA|SKIDROW|CPY|EMPRESS|FLT|DOGE|HOODLUM|RAZOR1911|RELOADED|PROPHET|DARKSiDERS|TiNYiSO|CHRONOS|SiMPLEX|ALI213|3DM|STEAMPUNKS|FCKDRM|ANOMALY|RUNE)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Cracked indicators
        private static readonly Regex CrackedRegex = new (@"\b(?<cracked>CRACKED|CRACK[\s._-]?ONLY|CRACK[\s._-]?FIX|NO[\s._-]?DRM)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // GOG releases
        private static readonly Regex GOGRegex = new (@"\b(?<gog>GOG(?:[._-]?RIP)?)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Steam releases
        private static readonly Regex SteamRegex = new (@"\b(?<steam>STEAM[\s._-]?RIP|STEAM[\s._-]?UNLOCKED)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Epic Games releases
        private static readonly Regex EpicRegex = new (@"\b(?<epic>EPIC[\s._-]?(?:GAMES)?[\s._-]?RIP)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Origin/EA releases
        private static readonly Regex OriginRegex = new (@"\b(?<origin>ORIGIN[\s._-]?RIP|EA[\s._-]?(?:APP)?[\s._-]?RIP)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Uplay/Ubisoft Connect releases
        private static readonly Regex UplayRegex = new (@"\b(?<uplay>UPLAY[\s._-]?RIP|UBISOFT[\s._-]?CONNECT[\s._-]?RIP)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Repack releases (FitGirl, DODI, XATAB, etc.)
        private static readonly Regex RepackRegex = new (@"\b(?<repack>REPACK|FITGIRL|DODI|XATAB|ELAMIGOS|COREPACK|MR[\s._-]?DJ|KAOS|DARCK[\s._-]?REPACKS?|MASQUERADE|CHOVKA|DECEPTICON|WANTERLUDE|R[\s.]?G[\s._-]?(?:МЕХАНИКИ|МЕХАНІКИ|MECHANICS|CATALYST|FREEDOM|STEAMGAMES))\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // ISO/Retail releases
        private static readonly Regex ISORegex = new (@"\b(?<iso>ISO|DISC[\s._-]?IMAGE)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RetailRegex = new (@"\b(?<retail>RETAIL|DVD[\s._-]?RIP|BD[\s._-]?RIP)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Portable releases
        private static readonly Regex PortableRegex = new (@"\b(?<portable>PORTABLE|NO[\s._-]?INSTALL)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Special modifiers
        private static readonly Regex PreloadRegex = new (@"\b(?<preload>PRELOAD|PRE[\s._-]?RELEASE)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Matches releases that are updates/patches only (not full games)
        // Examples: "Game Update v1.2", "Game Language Pack", but NOT "Game v1.2 FitGirl"
        private static readonly Regex UpdateOnlyRegex = new (@"\b(?<update>UPDATE(?:[\s._-]?ONLY)?|PATCH(?:[\s._-]?ONLY)?|LANGUAGE[\s._-]?PACK|HOTFIX)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex DLCRegex = new (@"\b(?<dlc>(?:INCL(?:UDES?)?[\s._-]?)?(?:ALL[\s._-]?)?DLC[sS]?|DLC[\s._-]?(?:PACK|UNLOCKER)|COMPLETE[\s._-]?(?:EDITION|PACK)|ULTIMATE[\s._-]?EDITION|GOTY|GAME[\s._-]?OF[\s._-]?THE[\s._-]?YEAR)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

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
        private static readonly Regex CompleteEditionRegex = new (@"\b(?<complete>COMPLETE[\s._-]?(?:EDITION|PACK)|DEFINITIVE[\s._-]?EDITION|ULTIMATE[\s._-]?EDITION|GOTY|GAME[\s._-]?OF[\s._-]?THE[\s._-]?YEAR|GOLD[\s._-]?EDITION|LEGENDARY[\s._-]?EDITION|PREMIUM[\s._-]?EDITION|(?:INCL(?:UDES?)?|WITH)[\s._-]?(?:ALL[\s._-]?)?DLC[sS]?|ALL[\s._-]?DLC[sS]?\b(?![\s._-]?(?:BUNDLE|ONLY)))\b",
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

        private static readonly Regex DemoHasLetterRegex = new (@"[A-Za-z]", RegexOptions.Compiled);

        // The "-GROUP" suffix of a scene name. Removing the demo metadata takes
        // the group with it, and the title regexes need it: a dotted name with
        // no trailing group ("Super.Mario.Odyssey") matches none of them, so
        // dropping the group turned the whole parse into null.
        private static readonly Regex DemoTrailingGroupRegex = new (@"-(?<group>[A-Za-z0-9]{2,})\s*$", RegexOptions.Compiled);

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
        // parser's DLC-component shape (Parser.ComponentWaveSuffix /
        // Parser.ComponentDlcSuffix) — this adds only the anchor, which is the
        // part that matters: an unexplained word between the game's title and
        // the marker means a DIFFERENT game whose title starts with the same
        // words, not an add-on of that game (#206).
        private static readonly Regex AddonMarkerPrefixRegex = new (
            @"^(?:" + Parser.ComponentWaveSuffix + @"|" + Parser.ComponentDlcSuffix +
            @"|UPDATE|PATCH|HOTFIX|ADDONS?|EXPANSION(?:[\s._-]?(?:PACK|PASS))?|SEASON[\s._-]?PASS|CONTENT[\s._-]?PACK|UNLOCKER|BUNDLE)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex MultiLangRegex = new (@"\b(?<multilang>MULTI[._-]?\d+|MULTi(?:LANGUAGE)?)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Proper/Repack revision patterns
        private static readonly Regex ProperRegex = new (@"\b(?<proper>PROPER)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex VersionRegex = new (@"[._\s-]v?(?<version>\d+(?:\.\d+)+)(?:[._\s-]|$)|[._\s-](?:BUILD|B)[._\s-]?(?<version>\d+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RealRegex = new (@"\b(?<real>REAL|PROPER[._-]?FIX)\b",
            RegexOptions.Compiled);

        // More comprehensive version regex for game releases
        // Handles both dot-separated (v1.2.3) and space-separated (v1 2 3) versions
        // Space-separated limited to 4 components (major minor patch build)
        // Update/Patch requires a version number (no trailing ? to avoid matching "Update" alone)
        // Patterns:
        // 1. v prefix with dotted version (v1.0.1, v.1.0.1, v 1.0.1, v1.0u4) - most common.
        //    A "+" may follow it: a repacker writes "v1.06+ DLC" for a version and its bundle.
        // 2. v prefix with date version (v20250317) - single number, 4+ digits
        // 3. Version with non-space delimiters and at least 3 parts (Game-1.2.3-SKIDROW)
        // 4. Space-separated after v (v1 0 1)
        // 5. Space-delimited version without v prefix (Game 1.12 MULTi9, Game? 1.0.11)
        // 6. Parenthesized version without v prefix ((1.0.11))
        // 7. Space-separated version without v prefix (Game 1 0 11 Release)
        // 8. Standalone build number before MULTi (jc141 format: Game 1131346 MULTi15)
        // 9. Build number (Build 12345, B12345)
        // 10. Update/Patch version
        // Negative lookahead excludes file sizes (52.9 GB)
        private static readonly Regex GameVersionRegex = new (
            @"[._\-\s\[\(]v[\.\s]?(?<version>\d+(?:\.\d+){1,3}[a-z]?\d*)(?![._]?\d*\s*[GMKT]i?B)(?=[._\-\s\]\)<,+]|$)|" +
            @"[._\-\s\[\(]v(?<spaceversion>\d+(?:\s+\d+){1,3})(?=[\s\-._\]\),]|$)|" +   // before dateversion so "v2026 05 25" doesn't collapse to just "2026"
            @"[._\-\s\[\(]v(?<dateversion>\d{4,})(?=[._\-\s\]\)<,]|$)|" +
            @"[._\-\s\[\(](?<alphaversion>\d+(?:[._]\d+){1,3})[._][a-z](?=[._\-\s\]\)<,]|$)|" +
            @"[._\-\s\[\(](?<alphasuffix>\d+(?:\.\d+){1,3})[a-z](?=[._\-\s\]\)<,]|$)|" +
            @"[._\-](?<version2>\d+(?:\.\d+){2,3})(?![._]?\d*\s*[GMKT]i?B)[._\-]|" +
            @"[\s\?\!](?<version3>\d+(?:\.\d+)+)(?![._]?\d*\s*[GMKT]i?B)(?=\s|$)|" +
            @"\((?<parenversion>\d+(?:\.\d+)+)\)|" +
            @"[\s\?\!](?<spacenov>\d+(?:\s+\d+){2,3})(?=\s|$)|" +
            @"\s(?<buildonly>\d{6,})(?=\s+MULTi)|" +
            @"[._\-\s\[\(](?:BUILD|B)[._\-\s]?r?(?<build>\d+)|" +
            @"[._\-\s\[\(](?:Update|Patch|Hotfix)[._\-\s\]\)]?v?(?<update>\d+(?:\.\d+)*)(?!\s+\d)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Parse game version from release title
        /// </summary>
        public static GameVersion ParseGameVersion(string name)
        {
            if (name.IsNullOrWhiteSpace())
            {
                return new GameVersion();
            }

            var match = GameVersionRegex.Match(name);
            if (!match.Success)
            {
                return new GameVersion();
            }

            // Try version group first (v1.0.1, v.1.0.1, v1.0u4)
            if (match.Groups["version"].Success)
            {
                var versionString = match.Groups["version"].Value;

                // Strip alphanumeric suffix like "u4" from "1.0u4"
                versionString = Regex.Replace(versionString, @"[a-z]\d*$", "", RegexOptions.IgnoreCase);
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try date version group (v20250317 - single number, 6+ digits)
            if (match.Groups["dateversion"].Success)
            {
                var versionString = match.Groups["dateversion"].Value;
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed game date version '{0}' from '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try alpha-suffixed GOG style versions (2.31.a -> 2.31, 2_31_a -> 2.31)
            if (match.Groups["alphaversion"].Success)
            {
                var versionString = match.Groups["alphaversion"].Value.Replace('_', '.');
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed alpha-suffixed game version '{0}' from '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            if (match.Groups["alphasuffix"].Success)
            {
                var versionString = match.Groups["alphasuffix"].Value;
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed alpha-suffixed game version '{0}' from '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try version2 group (1.2.3 without v prefix, requires non-space delimiters)
            if (match.Groups["version2"].Success)
            {
                var versionString = match.Groups["version2"].Value;
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from non-prefixed '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try version3 group (1.1.0.17370 without v prefix, space-delimited, exactly 4 parts)
            if (match.Groups["version3"].Success)
            {
                var versionString = match.Groups["version3"].Value;
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from space-delimited '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try space-separated version (v1 2 3 -> 1.2.3)
            // Convert space-separated to dot-separated for parsing
            if (match.Groups["spaceversion"].Success)
            {
                var versionString = match.Groups["spaceversion"].Value.Trim();
                versionString = Regex.Replace(versionString, @"\s+", ".");
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from space-separated '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try parenthesized version without v prefix (e.g., "(1.0.11)")
            if (match.Groups["parenversion"].Success)
            {
                var versionString = match.Groups["parenversion"].Value;
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from parenthesized '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try space-separated version without v prefix (e.g., "Game 1 0 11 Release")
            if (match.Groups["spacenov"].Success)
            {
                var versionString = match.Groups["spacenov"].Value.Trim();
                versionString = Regex.Replace(versionString, @"\s+", ".");
                if (GameVersion.TryParse(versionString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from space-separated no-v '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try buildonly group (standalone build number before MULTi, jc141 format)
            if (match.Groups["buildonly"].Success)
            {
                var buildString = "Build " + match.Groups["buildonly"].Value;
                if (GameVersion.TryParse(buildString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from standalone build '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try build number
            if (match.Groups["build"].Success)
            {
                var buildString = "Build " + match.Groups["build"].Value;
                if (GameVersion.TryParse(buildString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            // Try update number
            if (match.Groups["update"].Success)
            {
                var updateString = match.Groups["update"].Value;
                if (!string.IsNullOrEmpty(updateString) && GameVersion.TryParse(updateString, out var version))
                {
                    Logger.Trace("Parsed game version '{0}' from '{1}'", version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            return new GameVersion();
        }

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

            if (cleaned.IsNullOrWhiteSpace() || !DemoHasLetterRegex.IsMatch(cleaned))
            {
                return title;
            }

            // Put the release group back on, so the name still looks like the
            // scene shape the title regexes recognise.
            var groupMatch = DemoTrailingGroupRegex.Match(title, markerIndex);

            return groupMatch.Success ? cleaned + "-" + groupMatch.Groups["group"].Value : cleaned;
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
            var titleIdKind = ParseSwitchTitleIdKind(name);

            if (titleIdKind is ReleaseContentType.DlcOnly or ReleaseContentType.UpdateOnly)
            {
                Logger.Trace("Detected {0} from the Switch title id: {1}", titleIdKind, CleanseLogMessage.SanitizeLogParam(name));
                return titleIdKind;
            }

            // Default to unknown - could be base game only or undetected
            return ReleaseContentType.Unknown;
        }

        /// <summary>
        /// What a bracketed Switch title id says the file is: DlcOnly, UpdateOnly,
        /// BaseGame, or Unknown when the name carries no (usable) id.
        /// </summary>
        public static ReleaseContentType ParseSwitchTitleIdKind(string name)
        {
            return SwitchTitleId.ParseKind(name);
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

        public static QualityModel ParseQuality(string name)
        {
            Logger.Debug("Trying to parse quality for '{0}'", CleanseLogMessage.SanitizeLogParam(name));

            if (name.IsNullOrWhiteSpace())
            {
                return new QualityModel { Quality = Quality.Unknown };
            }

            name = name.Trim();
            var result = ParseQualityName(name);

            return result;
        }

        public static QualityModel ParseQualityName(string name)
        {
            var normalizedName = name.Replace('_', ' ').Replace('.', ' ').Trim();
            var result = ParseQualityModifiers(name, normalizedName);

            // Check for preload (incomplete/pre-release)
            if (PreloadRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Preload;
                return result;
            }

            // Check for GOG releases (DRM-free) - high priority
            if (GOGRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.GOG;
                return result;
            }

            // Check for update/patch only releases BEFORE scene groups.
            // Same patterns as ParseContentType, so the Quality and
            // ContentType channels agree on what counts as an update
            // ("Update.Build.r35080" and "Update.22" included) — and on what
            // does not (repacker bundles that merely mention an update).
            var updateName = MaskBundledContent(normalizedName);

            if (UpdatePatchOnlyRegex.IsMatch(updateName) ||
                ((VersionedUpdateRegex.IsMatch(updateName) || updateName.ContainsIgnoreCase("hotfix")) &&
                 !FullRepackerRegex.IsMatch(normalizedName)))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.UpdateOnly;
                return result;
            }

            // Check for repack releases BEFORE scene groups
            // (releases can have both scene group and repack, e.g., "EMPRESS DODI-Repack")
            if (RepackRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;

                // Check if it includes all DLC
                if (DLCRegex.IsMatch(normalizedName))
                {
                    result.Quality = Quality.RepackAllDLC;
                }
                else
                {
                    result.Quality = Quality.Repack;
                }

                return result;
            }

            // Check for portable releases BEFORE scene groups
            if (PortableRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Portable;
                return result;
            }

            // Check for scene releases (with or without crack)
            if (SceneGroupRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;

                if (CrackedRegex.IsMatch(normalizedName))
                {
                    result.Quality = Quality.SceneCracked;
                }
                else
                {
                    result.Quality = Quality.Scene;
                }

                return result;
            }

            // Check for Steam rips
            if (SteamRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Steam;
                return result;
            }

            // Check for Epic rips
            if (EpicRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Epic;
                return result;
            }

            // Check for Origin rips
            if (OriginRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Origin;
                return result;
            }

            // Check for Uplay rips
            if (UplayRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Uplay;
                return result;
            }

            // Check for ISO/disc image releases
            if (ISORegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.ISO;
                return result;
            }

            // Check for retail releases
            if (RetailRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Retail;
                return result;
            }

            // Check for cracked releases without scene group
            if (CrackedRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.SceneCracked;
                return result;
            }

            // Check for multi-language indicator
            if (MultiLangRegex.IsMatch(normalizedName))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.MultiLang;
                return result;
            }

            // Default to scene if nothing else matches but has common game release patterns
            if (Regex.IsMatch(normalizedName, @"[-_.](?:x86|x64|win(?:32|64)?|pc)[-_.]", RegexOptions.IgnoreCase))
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = Quality.Scene;
                return result;
            }

            return result;
        }

        /// <summary>
        /// Blank out the parts of a name that list what a release contains rather
        /// than what it is (see <see cref="ContainerListGroupRegex"/>).
        /// </summary>
        /// <remarks>
        /// A "+" list bundles its add-ons WITH a game only when what stands before
        /// the first "+" is itself the game: "Fate/Samurai Remnant - DLC+Update" is
        /// an add-on pair, so its markers are left alone.
        /// </remarks>
        private static string MaskBundledContent(string normalizedName)
        {
            // A port note says where the game came from ("(homebrew port + DLC)"),
            // not what this release adds to it.
            var masked = ContainerListGroupRegex.Replace(ConsoleTitleParser.RemovePortNote(normalizedName), " ");
            var plusIndex = masked.IndexOf('+');

            if (plusIndex < 0 || ParseContentType(masked.Substring(0, plusIndex)) != ReleaseContentType.Unknown)
            {
                return masked;
            }

            return BundledAddonRegex.Replace(masked, " ");
        }

        private static QualityModel ParseQualityModifiers(string name, string normalizedName)
        {
            var result = new QualityModel { Quality = Quality.Unknown };

            // Match against the raw name: the regex needs the [._-] delimiters and
            // literal dots that normalization has already replaced with spaces.
            var versionRegexResult = VersionRegex.Match(name);

            if (versionRegexResult.Success)
            {
                // For games, version usually indicates a specific build, not a revision
                result.RevisionDetectionSource = QualityDetectionSource.Name;
            }

            if (ProperRegex.IsMatch(normalizedName))
            {
                result.Revision.Version = 2;
                result.RevisionDetectionSource = QualityDetectionSource.Name;
            }

            var realRegexResult = RealRegex.Matches(name);

            if (realRegexResult.Count > 0)
            {
                result.Revision.Real = realRegexResult.Count;
                result.RevisionDetectionSource = QualityDetectionSource.Name;
            }

            return result;
        }
    }
}
