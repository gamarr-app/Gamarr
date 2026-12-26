namespace NzbDrone.Core.MetadataSource
{
    /// <summary>
    /// A search term that names a game by a source's id, "igdb:123" or
    /// "igdbid:123".
    /// </summary>
    internal static class IdLookupQuery
    {
        public static bool TryParse(string lowerTitle, string source, out string ids)
        {
            if (!lowerTitle.StartsWith(source + ":") && !lowerTitle.StartsWith(source + "id:"))
            {
                ids = null;
                return false;
            }

            ids = lowerTitle.Split(':')[1].Trim();
            return true;
        }
    }
}
