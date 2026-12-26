using NzbDrone.Core.ImportLists.Steam;

namespace NzbDrone.Core.ImportLists.SteamLibrary
{
    public class SteamLibraryRequestGenerator : SteamRequestGeneratorBase
    {
        public SteamLibrarySettings Settings { get; set; }

        protected override string SteamUserId => Settings.SteamUserId;

        protected override string GetListUrl(string steamId)
        {
            return $"https://api.steampowered.com/IPlayerService/GetOwnedGames/v0001/" +
                   $"?key={Settings.SteamApiKey.Trim()}" +
                   $"&steamid={steamId}" +
                   "&include_appinfo=true" +
                   "&include_played_free_games=true" +
                   "&format=json";
        }
    }
}
