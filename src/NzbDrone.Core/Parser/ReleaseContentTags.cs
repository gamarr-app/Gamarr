using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// The list of what a release comes with, written after the game's name:
    /// "Game incl DLC", "Game + Update v1.2", "Game All DLCs". None of it is
    /// part of the name (#320).
    /// </summary>
    /// <remarks>
    /// Narrow on purpose, because a wrong grab is worse than a miss: only a
    /// word that opens such a list together with content it is known to hold
    /// ends the name. A bare "DLC" or "Update" does not, since that is what
    /// tells an add-on apart from its game, and neither does "+" in front of
    /// anything else ("Mario + Rabbids"). Edition words are part of the name
    /// here; the title match decides about those.
    /// </remarks>
    internal static class ReleaseContentTags
    {
        internal const string Inclusion = @"incl(?:udes?|uding)?";

        // "All", "2", "v1.6.0" between the word that opens the list and what it
        // names. Each must be followed by a separator, so a run of digits splits
        // only one way.
        internal const string Qualifiers = @"(?:(?:all|the|latest|previous|v?\d+)[\s._-]+)*";

        private const string Start = @"(?<![\p{L}\p{N}])";
        private const string End = @"(?![\p{L}\p{N}])";

        // "DLC Unlocker", "DLC Pack", "Update Only": the name of an add-on
        // release, not something a game comes with.
        private const string NotAnAddOnName = @"(?![\s._-]*(?:only|unlocker|bundle|pack)" + End + ")";

        private const string Content = @"(?:DLCs?|Updates?|Patch(?:es)?|Hotfix|Language[\s._-]*Packs?|Bonus[\s._-]+Content|Add[\s._-]?Ons?)" + End + NotAnAddOnName;

        private static readonly char[] Separators = { ' ', '.', '_', '-', '+', '&', ',', ':', '(', '[', '{' };

        // The last two alternatives are what is left of a list another title shape
        // cut in the middle: "Game Incl" of "Game.Incl.Update.v1.2", "Game +" of
        // "Game + Update v1.2".
        private static readonly Regex ListRegex = new Regex(
            Start + Inclusion + End + @"[\s._-]*" + Qualifiers + Content +
            "|" + Start + "with" + @"[\s._-]+" + Qualifiers + "DLCs?" + End + NotAnAddOnName +
            "|" + Start + @"(?:(?:and|plus)[\s._-]+)?all[\s._-]+(?:the[\s._-]+)?DLCs?" + End + NotAnAddOnName +
            @"|\+[\s._-]*" + Qualifiers + Content +
            "|" + Start + Inclusion + @"[\s._\])-]*$" +
            @"|(?<=[\s._])\+[\s._]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// The name in front of the list, or the text unchanged when it has no
        /// list or nothing would be left. The result is always a prefix of the
        /// text.
        /// </summary>
        internal static string Cut(string text)
        {
            if (text.IsNullOrWhiteSpace())
            {
                return text;
            }

            var match = ListRegex.Match(text);

            if (!match.Success)
            {
                return text;
            }

            var name = text.Substring(0, match.Index).TrimEnd(Separators);

            return name.Any(char.IsLetterOrDigit) ? name : text;
        }
    }
}
