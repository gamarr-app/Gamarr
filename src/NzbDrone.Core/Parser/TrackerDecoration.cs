using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// The decoration a tracker indexer appends to a release name:
    /// "Game.Name.v1.5-GROUP (2014) [Windows / English / P2P]".
    /// </summary>
    /// <remarks>
    /// The release name in front of it is an ordinary release name, and the
    /// parser reads such names well, but the title regexes are anchored at the
    /// END of the name, so every release shape had to be taught about the
    /// decoration one at a time - and a name whose shape had not been taught
    /// (a version followed by REPACK2, an unlisted group) fell to the year
    /// regex, which takes everything before "(year)" as the game's title.
    /// Cutting the decoration off first lets the release shapes see the name
    /// they were written for. What the decoration says (the year, the platform)
    /// is handed back so the caller can put it on the result.
    ///
    /// The decoration is recognised by its platform bracket - the bracket whose
    /// first field names a platform, followed by a slash: "[Windows / ...]".
    /// A bracket that only has a slash in it ("[RUS / ENG]") is not enough, so
    /// a name with a "(year)" and a slash in a bracket stays what it was.
    /// </remarks>
    public class TrackerDecoration
    {
        // name, then optionally "(year)" and slash-free tag brackets, then the
        // platform bracket, then slash-free tag brackets ("[DLC]"). The name is
        // lazy so the decoration starts at the FIRST place the rest fits, which
        // keeps a bracket that belongs to the release ("[FitGirl Repack]") in
        // the name when a year follows it.
        private static readonly Regex DecorationRegex = new Regex(
            @"^(?<name>.*?\S)(?:[\s_]+\((?<year>(?:19|20)\d{2})\)(?:[\s_]*\[[^\]/]*\])*)?[\s_]*\[(?<platform>[^\]/]+?)\s*/[^\]]*\](?:[\s_]*\[[^\]/]*\])*\s*$",
            RegexOptions.Compiled);

        // PlatformParser deliberately never answers PC: a scene name that says
        // nothing about its platform is not a statement about it. A tracker's
        // platform field is one, so "Windows" is read here.
        private static readonly Regex WindowsPlatformRegex = new Regex(
            @"^(?:Windows|Win|PC)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private TrackerDecoration()
        {
        }

        /// <summary>The release name with the decoration cut off.</summary>
        public string ReleaseName { get; private set; }

        /// <summary>The year in the decoration, or 0 when it has none.</summary>
        public int Year { get; private set; }

        /// <summary>The platform the tracker names for the release.</summary>
        public PlatformFamily Platform { get; private set; }

        /// <summary>The platform as the tracker wrote it ("Windows", "Switch 2").</summary>
        public string PlatformName { get; private set; }

        // A tracker states the platform of its release in the decoration
        // ("[Windows / ...]"), and PlatformParser never reads one out of a
        // release name that carries no tag of its own. It is a statement and
        // not a guess, so it is used whichever shape read the name: the
        // release name's own tag ("NSW", "Linux") wins, the tracker's field
        // fills in when the name had none. A PC read off the release group is
        // not a tag of the name's own (no tag ever reads as PC), so the
        // tracker's field outranks it.
        internal static void FillPlatform(ParsedGameInfo result, string title)
        {
            if (result != null && result.Platform is PlatformFamily.Unknown or PlatformFamily.PC)
            {
                var decoration = Parse(title);

                if (decoration != null)
                {
                    result.Platform = decoration.Platform;
                    result.PlatformString = decoration.PlatformName;
                }
            }
        }

        /// <summary>
        /// Split a decorated release name, or null when the name carries no
        /// decoration whose first field is a platform.
        /// </summary>
        public static TrackerDecoration Parse(string title)
        {
            // Every release name goes through here, and the decoration cannot
            // exist without its bracket and the slash inside it.
            if (title.IsNullOrWhiteSpace() || title.IndexOf('[') < 0 || title.IndexOf('/') < 0)
            {
                return null;
            }

            var match = DecorationRegex.Match(title);

            if (!match.Success)
            {
                return null;
            }

            var platformName = match.Groups["platform"].Value.Replace('_', ' ').Trim();
            var platform = WindowsPlatformRegex.IsMatch(platformName) ? PlatformFamily.PC : PlatformParser.ParsePlatformName(platformName);

            if (platform == PlatformFamily.Unknown)
            {
                return null;
            }

            return new TrackerDecoration
            {
                ReleaseName = match.Groups["name"].Value,
                Year = int.TryParse(match.Groups["year"].Value, out var year) ? year : 0,
                Platform = platform,
                PlatformName = platformName
            };
        }
    }
}
