using System;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// The game version or build number a release name states.
    /// </summary>
    public static class GameVersionParser
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(GameVersionParser));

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

        // How each named group of GameVersionRegex is turned into something
        // GameVersion reads. The groups sit in separate alternatives, so a
        // match fills only one of them.
        private static readonly (string Group, Func<string, string> ToVersion, string Message)[] VersionShapes =
        {
            // "u4" in "1.0u4" is a suffix, not part of the version
            ("version", value => Regex.Replace(value, @"[a-z]\d*$", "", RegexOptions.IgnoreCase), "Parsed game version '{0}' from '{1}'"),
            ("dateversion", value => value, "Parsed game date version '{0}' from '{1}'"),

            // GOG style: 2.31.a -> 2.31, 2_31_a -> 2.31
            ("alphaversion", value => value.Replace('_', '.'), "Parsed alpha-suffixed game version '{0}' from '{1}'"),
            ("alphasuffix", value => value, "Parsed alpha-suffixed game version '{0}' from '{1}'"),
            ("version2", value => value, "Parsed game version '{0}' from non-prefixed '{1}'"),
            ("version3", value => value, "Parsed game version '{0}' from space-delimited '{1}'"),

            // v1 2 3 -> 1.2.3
            ("spaceversion", DotSeparated, "Parsed game version '{0}' from space-separated '{1}'"),
            ("parenversion", value => value, "Parsed game version '{0}' from parenthesized '{1}'"),
            ("spacenov", DotSeparated, "Parsed game version '{0}' from space-separated no-v '{1}'"),

            // jc141 writes a bare build number before MULTi
            ("buildonly", value => "Build " + value, "Parsed game version '{0}' from standalone build '{1}'"),
            ("build", value => "Build " + value, "Parsed game version '{0}' from '{1}'"),
            ("update", value => value, "Parsed game version '{0}' from '{1}'")
        };

        public static GameVersion Parse(string name)
        {
            if (name.IsNullOrWhiteSpace())
            {
                return new GameVersion();
            }

            var match = GameVersionRegex.Match(name);

            foreach (var (group, toVersion, message) in VersionShapes)
            {
                if (match.Groups[group].Success && GameVersion.TryParse(toVersion(match.Groups[group].Value), out var version))
                {
                    Logger.Trace(message, version, CleanseLogMessage.SanitizeLogParam(name));
                    return version;
                }
            }

            return new GameVersion();
        }

        private static string DotSeparated(string value)
        {
            return Regex.Replace(value.Trim(), @"\s+", ".");
        }
    }
}
