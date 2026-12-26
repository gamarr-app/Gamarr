using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.ImportLists.Gog;

namespace NzbDrone.Core.ImportLists.GogWishlist
{
    public class GogWishlistRequestGenerator : IImportListRequestGenerator
    {
        // 100 products per page, 10 pages = 1000 items (MaxNumResultsPerQuery).
        private const int MaxPages = 10;

        public GogWishlistSettings Settings { get; set; }
        public Logger Logger { get; set; }

        public virtual ImportListPageableRequestChain GetGames()
        {
            return GogProfilePages.Build(Settings.Username, "wishlist", HttpAccept.Html, MaxPages);
        }
    }
}
