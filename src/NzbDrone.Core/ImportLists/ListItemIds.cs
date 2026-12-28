using System.Collections.Generic;

namespace NzbDrone.Core.ImportLists
{
    /// <summary>
    /// Hash-set wrapper over the identity ids of a set of list items (or
    /// exclusions), so membership tests are O(1) instead of a nested scan.
    /// Only positive ids are ever matched: 0 means "not set" for both
    /// Steam App ID (primary) and IGDB ID (secondary).
    /// </summary>
    internal class ListItemIds
    {
        private readonly HashSet<int> _steamAppIds = new HashSet<int>();
        private readonly HashSet<int> _igdbIds = new HashSet<int>();

        public ListItemIds()
        {
        }

        public ListItemIds(IEnumerable<(int SteamAppId, int IgdbId)> items)
        {
            foreach (var item in items)
            {
                Add(item.SteamAppId, item.IgdbId);
            }
        }

        public void Add(int steamAppId, int igdbId)
        {
            if (steamAppId > 0)
            {
                _steamAppIds.Add(steamAppId);
            }

            if (igdbId > 0)
            {
                _igdbIds.Add(igdbId);
            }
        }

        public bool Contains(int steamAppId, int igdbId)
        {
            return (steamAppId > 0 && _steamAppIds.Contains(steamAppId)) ||
                   (igdbId > 0 && _igdbIds.Contains(igdbId));
        }
    }
}
