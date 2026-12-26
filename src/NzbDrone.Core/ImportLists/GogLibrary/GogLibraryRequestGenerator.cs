using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.ImportLists.Gog;

namespace NzbDrone.Core.ImportLists.GogLibrary
{
    public class GogLibraryRequestGenerator : IImportListRequestGenerator
    {
        // 50 games per page, 20 pages = 1000 items (MaxNumResultsPerQuery).
        private const int MaxPages = 20;

        public GogLibrarySettings Settings { get; set; }
        public Logger Logger { get; set; }

        public virtual ImportListPageableRequestChain GetGames()
        {
            return GogProfilePages.Build(Settings.Username, "games/stats", HttpAccept.Json, MaxPages);
        }
    }
}
