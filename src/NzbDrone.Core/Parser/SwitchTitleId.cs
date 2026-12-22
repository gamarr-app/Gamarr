using System;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    /// <summary>
    /// The one definition of a Nintendo Switch title id in a release name, and
    /// what it says about the release.
    /// </summary>
    /// <remarks>
    /// A dump names itself with a bracketed run of 16 hex digits -
    /// "Kirby and the Forgotten Land [01004D300C5AE000][v0] nsp" - and it is the
    /// one marker an uploader cannot forget to write. Three things read it, and
    /// they used to carry three separate regexes: the title cleaner (which strips
    /// it so the id does not end up inside the game name), the content-type
    /// parser, and the ownfoil rename profile. The platform parser read none of
    /// them, so a name whose ONLY Switch marker was the id ("Hauntii
    /// [0100BB801B79C000]") came back with no platform at all.
    ///
    /// The first byte of the id is the platform. Switch 1 applications start
    /// 01, and a native Switch 2 application starts 04 (almost always 0400:
    /// Mario Kart World is 0400C3F00006E000, Donkey Kong Bananza
    /// 040074A01BF12000, as listed on switchbrew.org's Switch 2 title list). A
    /// Switch 1 game's Switch 2 upgrade reuses its program id with that byte
    /// changed from 01 to 04.
    ///
    /// The KIND (base, update, DLC) is only defined for Switch 1 ids, where
    /// updates and add-ons are derived from the base id. Nothing equivalent is
    /// documented for Switch 2, and real 04 ids that are plainly editions or
    /// updates do not follow it, so a 04 id reports a platform and no kind.
    /// </remarks>
    public static class SwitchTitleId
    {
        // Any version group directly after the id belongs to it, so it goes
        // with it when the id is stripped. Square or round brackets, as
        // trackers use both.
        // Public because the ownfoil rename profile has to read the id back out
        // of the same names this strips it from.
        public static readonly Regex Pattern = new Regex(
            @"[\[(](?<titleid>0[14][0-9A-F]{14})[\])](?:\s*[\[(]v?[\d.]+[\])])*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// The platform a title id names: Switch for 01, Switch 2 for 04, and
        /// Unknown when the name carries no id.
        /// </summary>
        public static PlatformFamily ParsePlatform(string name)
        {
            var id = FindId(name);

            if (id == null)
            {
                return PlatformFamily.Unknown;
            }

            return IsSwitch2Id(id) ? PlatformFamily.NintendoSwitch2 : PlatformFamily.NintendoSwitch;
        }

        /// <summary>
        /// What the id says the file is: DlcOnly, UpdateOnly, BaseGame, or
        /// Unknown when the name carries no usable id.
        /// </summary>
        /// <remarks>
        /// A base application ends in 000 with an even 13th hex digit, its
        /// update is the base id + 0x800, and add-on content sits in the
        /// odd-numbered 0x1000 blocks after the base.
        /// </remarks>
        public static ReleaseContentType ParseKind(string name)
        {
            var id = FindId(name);

            if (id == null || IsSwitch2Id(id))
            {
                return ReleaseContentType.Unknown;
            }

            var block = Convert.ToInt32(id[12].ToString(), 16);
            var low = id.Substring(13);

            if (block % 2 == 1)
            {
                return ReleaseContentType.DlcOnly;
            }

            if (low == "800")
            {
                return ReleaseContentType.UpdateOnly;
            }

            return low == "000" ? ReleaseContentType.BaseGame : ReleaseContentType.Unknown;
        }

        private static string FindId(string name)
        {
            if (name.IsNullOrWhiteSpace())
            {
                return null;
            }

            var match = Pattern.Match(name);

            return match.Success ? match.Groups["titleid"].Value : null;
        }

        private static bool IsSwitch2Id(string id)
        {
            return id.StartsWith("04", StringComparison.Ordinal);
        }
    }
}
