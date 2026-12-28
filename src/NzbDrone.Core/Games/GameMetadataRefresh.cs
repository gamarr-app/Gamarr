using System.Linq;
using NzbDrone.Core.MetadataSource.Compatibility;

namespace NzbDrone.Core.Games
{
    // What a refresh stores besides the fields Radarr's RefreshMovieService copies
    internal static class GameMetadataRefresh
    {
        public static void ApplySourceExtras(this GameMetadata gameMetadata, GameMetadata gameInfo)
        {
            // Not every metadata source supplies these, so one that doesn't
            // leaves the stored value alone.
            gameMetadata.IgdbSlug = gameInfo.IgdbSlug ?? gameMetadata.IgdbSlug;
            gameMetadata.Developer = gameInfo.Developer ?? gameMetadata.Developer;
            gameMetadata.Publisher = gameInfo.Publisher ?? gameMetadata.Publisher;
            gameMetadata.GameEngine = gameInfo.GameEngine ?? gameMetadata.GameEngine;

            if (gameInfo.Platforms != null && gameInfo.Platforms.Any())
            {
                gameMetadata.Platforms = gameInfo.Platforms;
            }

            if (gameInfo.GameModes != null && gameInfo.GameModes.Any())
            {
                gameMetadata.GameModes = gameInfo.GameModes;
            }

            if (gameInfo.Themes != null && gameInfo.Themes.Any())
            {
                gameMetadata.Themes = gameInfo.Themes;
            }

            // Update parent game ID for DLC linking
            if (gameInfo.ParentGameId > 0)
            {
                gameMetadata.ParentGameId = gameInfo.ParentGameId;
            }

            // Update DLC IDs and references
            if (gameInfo.IgdbDlcIds != null && gameInfo.IgdbDlcIds.Any())
            {
                gameMetadata.IgdbDlcIds = gameInfo.IgdbDlcIds;
            }

            if (gameInfo.SteamDlcIds != null && gameInfo.SteamDlcIds.Any())
            {
                gameMetadata.SteamDlcIds = gameInfo.SteamDlcIds;
            }

            if (gameInfo.DlcReferences != null && gameInfo.DlcReferences.Any())
            {
                gameMetadata.DlcReferences = gameInfo.DlcReferences;
            }
        }

        public static void RefreshCompatibility(this IProvideGameCompatibility gameCompatibility, Game game, GameMetadata gameMetadata, GameMetadata gameInfo)
        {
            // A game added through IGDB has no SteamAppId of its own, so it is rated by the app IGDB links to
            var ratedSteamAppId = gameMetadata.SteamAppId > 0 ? gameMetadata.SteamAppId : gameInfo.LinkedSteamAppId;

            if (ratedSteamAppId > 0 && game.IsPcEntry())
            {
                gameMetadata.Compatibility = gameCompatibility.GetCompatibility(ratedSteamAppId, gameMetadata.Compatibility);
            }
        }
    }
}
