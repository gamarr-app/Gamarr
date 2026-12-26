using NzbDrone.Core.ImportLists.Steam;

namespace NzbDrone.Core.ImportLists.SteamWishlist
{
    public class SteamWishlistRequestGenerator : SteamRequestGeneratorBase
    {
        public SteamWishlistSettings Settings { get; set; }

        protected override string SteamUserId => Settings.SteamUserId;

        protected override string GetListUrl(string steamId)
        {
            return $"https://api.steampowered.com/IWishlistService/GetWishlist/v1/?steamid={steamId}";
        }
    }
}
