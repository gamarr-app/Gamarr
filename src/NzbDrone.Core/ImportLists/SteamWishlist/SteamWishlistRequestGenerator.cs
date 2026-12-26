using System.Text.RegularExpressions;
using System.Xml;
using NzbDrone.Core.ImportLists.Steam;

namespace NzbDrone.Core.ImportLists.SteamWishlist
{
    public class SteamWishlistRequestGenerator : SteamRequestGeneratorBase
    {
        private static readonly Regex SteamId64Regex = new (@"<steamID64>\s*(?<id>\d+)\s*</steamID64>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public SteamWishlistSettings Settings { get; set; }

        protected override string SteamUserId => Settings.SteamUserId;

        protected override string GetListUrl(string steamId)
        {
            return $"https://api.steampowered.com/IWishlistService/GetWishlist/v1/?steamid={steamId}";
        }

        // Steam serves the profile XML with unescaped entities in user-supplied fields (summary, group
        // names, ...), which makes it invalid XML. We only ever want steamID64, so fall back to a plain
        // text match rather than failing the whole import list on someone else's malformed profile blurb.
        protected override string ParseSteamId64(string content)
        {
            try
            {
                return base.ParseSteamId64(content);
            }
            catch (XmlException ex)
            {
                Logger.Debug(ex, "Steam profile XML is malformed, falling back to extracting steamID64 directly");

                var match = SteamId64Regex.Match(content);

                return match.Success ? match.Groups["id"].Value : null;
            }
        }
    }
}
