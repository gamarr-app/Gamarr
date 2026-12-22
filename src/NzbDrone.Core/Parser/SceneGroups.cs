using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// The scene release groups the parser knows by name, and what a name says
    /// about the platform of a release. One list, so the shapes that read a
    /// "Game-GROUP" name and the platform fallback cannot drift apart.
    /// </summary>
    public static class SceneGroups
    {
        // Name and whether the group releases for PC and nothing else. A group is
        // flagged only when it is a cracking/scene group that has never put out a
        // console dump; one that also does console titles, or whose platform is
        // not established, stays false so its releases keep reading as "no
        // platform stated".
        //
        //  * BiGMAC puts out Mac builds, where "PC" would be the wrong member of
        //    the family.
        //  * GGn is a tracker whose uploads cover every platform, and rG, kDD,
        //    TRSi and Unleashed are short or ordinary words that other scenes
        //    and plain titles ("Sonic-Unleashed") also end in.
        private static readonly (string Name, bool PcExclusive)[] Groups =
        {
            ("PLAZA", true),
            ("CODEX", true),
            ("SKIDROW", true),
            ("CPY", true),
            ("EMPRESS", true),
            ("FLT", true),
            ("HOODLUM", true),
            ("RAZOR1911", true),
            ("RAZOR", true),
            ("RazorDOX", true),
            ("RELOADED", true),
            ("PROPHET", true),
            ("DARKSiDERS", true),
            ("TiNYiSO", true),
            ("CHRONOS", true),
            ("SiMPLEX", true),
            ("RUNE", true),
            ("HI2U", true),
            ("TENOKE", true),
            ("DELiGHT", true),
            ("DINOByTES", true),
            ("bADkARMA", true),
            ("PLAYMAGiC", true),
            ("voices38", true),
            ("I_KnoW", true),
            ("InsaneRamZes", true),
            ("BiGMAC", false),
            ("rG", false),
            ("Unleashed", false),
            ("TRSi", false),
            ("kDD", false),
            ("oNePiEcE", true),
            ("GOG", true),
            ("GGn", false)
        };

        private static readonly HashSet<string> PcExclusiveNames = new (
            Groups.Where(g => g.PcExclusive).Select(g => g.Name),
            StringComparer.OrdinalIgnoreCase);

        // Hyphenated scene groups seen in real release names (srrdb corpus), as the
        // alternation the "-GROUP$" regexes embed.
        private static readonly string Alternation = string.Join("|", Groups.Select(g => g.Name));

        public static string HyphenAlternation => Alternation;

        /// <summary>
        /// A group that releases for PC only, so a release of it is a PC release
        /// whether or not its name carries a platform tag.
        /// </summary>
        public static bool IsPcExclusive(string releaseGroup)
        {
            return releaseGroup.IsNotNullOrWhiteSpace() && PcExclusiveNames.Contains(releaseGroup.Trim());
        }
    }
}
