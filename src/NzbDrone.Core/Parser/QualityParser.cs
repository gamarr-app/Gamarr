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

        private static readonly Regex DLCRegex = new (@"\b(?<dlc>(?:INCL(?:UDES?)?[\s._-]?)?(?:ALL[\s._-]?)?DLC[sS]?|DLC[\s._-]?(?:PACK|UNLOCKER)|COMPLETE[\s._-]?(?:EDITION|PACK)|ULTIMATE[\s._-]?EDITION|GOTY|GAME[\s._-]?OF[\s._-]?THE[\s._-]?YEAR)\b",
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

        public static GameVersion ParseGameVersion(string name)
        {
            return GameVersionParser.Parse(name);
        }

        /// <summary>
        /// What a bracketed Switch title id says the file is: DlcOnly, UpdateOnly,
        /// BaseGame, or Unknown when the name carries no (usable) id.
        /// </summary>
        public static ReleaseContentType ParseSwitchTitleIdKind(string name)
        {
            return SwitchTitleId.ParseKind(name);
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

            var quality = MatchQuality(normalizedName);

            if (quality != Quality.Unknown)
            {
                result.SourceDetectionSource = QualityDetectionSource.Name;
                result.Quality = quality;
            }

            return result;
        }

        // The first kind of release the name says it is, in order of precedence.
        private static Quality MatchQuality(string normalizedName)
        {
            // Preload (incomplete/pre-release)
            if (PreloadRegex.IsMatch(normalizedName))
            {
                return Quality.Preload;
            }

            // GOG releases (DRM-free) - high priority
            if (GOGRegex.IsMatch(normalizedName))
            {
                return Quality.GOG;
            }

            // Update/patch only releases BEFORE scene groups
            if (ContentTypeParser.NamesUpdateOnly(normalizedName))
            {
                return Quality.UpdateOnly;
            }

            // Repacks BEFORE scene groups (releases can have both a scene group and
            // a repack, e.g. "EMPRESS DODI-Repack"), with or without all DLC
            if (RepackRegex.IsMatch(normalizedName))
            {
                return DLCRegex.IsMatch(normalizedName) ? Quality.RepackAllDLC : Quality.Repack;
            }

            // Portable releases BEFORE scene groups
            if (PortableRegex.IsMatch(normalizedName))
            {
                return Quality.Portable;
            }

            // Scene releases (with or without crack)
            if (SceneGroupRegex.IsMatch(normalizedName))
            {
                return CrackedRegex.IsMatch(normalizedName) ? Quality.SceneCracked : Quality.Scene;
            }

            // Store rips
            if (SteamRegex.IsMatch(normalizedName))
            {
                return Quality.Steam;
            }

            if (EpicRegex.IsMatch(normalizedName))
            {
                return Quality.Epic;
            }

            if (OriginRegex.IsMatch(normalizedName))
            {
                return Quality.Origin;
            }

            if (UplayRegex.IsMatch(normalizedName))
            {
                return Quality.Uplay;
            }

            // ISO/disc image releases
            if (ISORegex.IsMatch(normalizedName))
            {
                return Quality.ISO;
            }

            // Retail releases
            if (RetailRegex.IsMatch(normalizedName))
            {
                return Quality.Retail;
            }

            // Cracked releases without scene group
            if (CrackedRegex.IsMatch(normalizedName))
            {
                return Quality.SceneCracked;
            }

            // Multi-language indicator
            if (MultiLangRegex.IsMatch(normalizedName))
            {
                return Quality.MultiLang;
            }

            // Default to scene if nothing else matches but has common game release patterns
            if (Regex.IsMatch(normalizedName, @"[-_.](?:x86|x64|win(?:32|64)?|pc)[-_.]", RegexOptions.IgnoreCase))
            {
                return Quality.Scene;
            }

            return Quality.Unknown;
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
