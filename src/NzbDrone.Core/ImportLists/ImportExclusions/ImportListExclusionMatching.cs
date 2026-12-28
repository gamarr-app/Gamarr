namespace NzbDrone.Core.ImportLists.ImportExclusions
{
    public static class ImportListExclusionMatching
    {
        // By either id. An id of 0 is unknown and matches nothing.
        public static bool Matches(this ImportListExclusion exclusion, int igdbId, int steamAppId)
        {
            return (igdbId > 0 && exclusion.IgdbId == igdbId) ||
                   (steamAppId > 0 && exclusion.SteamAppId == steamAppId);
        }
    }
}
