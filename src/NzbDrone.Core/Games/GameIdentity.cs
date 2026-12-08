namespace NzbDrone.Core.Games
{
    // The one place that says which ids identify a game and how two rows are
    // compared. Steam and IGDB are optional (Steam works without a key, IGDB
    // needs credentials) and a game found only on RAWG carries neither, so an
    // id of 0 means "unknown", never a value: two games that both have id 0
    // are NOT the same game. Every add, duplicate, upsert and refresh path goes
    // through here instead of testing the ids one by one.
    public static class GameIdentity
    {
        public static bool HasIdentity(int igdbId, int steamAppId, int rawgId)
        {
            return igdbId > 0 || steamAppId > 0 || rawgId > 0;
        }

        public static bool HasIdentity(GameMetadata metadata)
        {
            return metadata != null && HasIdentity(metadata.IgdbId, metadata.SteamAppId, metadata.RawgId);
        }

        // A game found only on RAWG. RAWG is the weakest id, so it is only
        // the identity of a game that has no Steam or IGDB id.
        public static bool IsRawgOnly(int igdbId, int steamAppId, int rawgId)
        {
            return igdbId <= 0 && steamAppId <= 0 && rawgId > 0;
        }

        public static bool IsRawgOnly(GameMetadata metadata)
        {
            return metadata != null && IsRawgOnly(metadata.IgdbId, metadata.SteamAppId, metadata.RawgId);
        }

        // True when both rows carry the same id. Steam and IGDB ids are
        // compared first. A RAWG id only counts when one of the two rows is
        // RAWG-only: two rows that each have a Steam or IGDB id are told apart
        // by it, even if RAWG lumps them together.
        public static bool IsSame(GameMetadata a, GameMetadata b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            if (a.SteamAppId > 0 && a.SteamAppId == b.SteamAppId)
            {
                return true;
            }

            if (a.IgdbId > 0 && a.IgdbId == b.IgdbId)
            {
                return true;
            }

            return a.RawgId > 0 && a.RawgId == b.RawgId && (IsRawgOnly(a) || IsRawgOnly(b));
        }

        public static bool IsSame(Game a, Game b)
        {
            return IsSame(a?.GameMetadata?.Value, b?.GameMetadata?.Value);
        }

        // A stable key for grouping rows that are the same game, or null when
        // the row carries no id at all (callers fall back to the title).
        public static string Key(int igdbId, int steamAppId, int rawgId)
        {
            if (igdbId > 0)
            {
                return $"igdb:{igdbId}";
            }

            if (steamAppId > 0)
            {
                return $"steam:{steamAppId}";
            }

            return rawgId > 0 ? $"rawg:{rawgId}" : null;
        }
    }
}
