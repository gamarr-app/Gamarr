using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Core.ImportLists.ImportListGames;

namespace NzbDrone.Core.ImportLists.Gog
{
    public abstract class GogProductParser : IParseImportListResponse
    {
        public IList<ImportListGame> ParseResponse(ImportListResponse importListResponse)
        {
            return ParseProducts(importListResponse)
                .Select(p => new ImportListGame
                {
                    Title = p.Title,
                    Year = p.Year
                })
                .ToList();
        }

        public abstract IList<GogProduct> ParseProducts(ImportListResponse importListResponse);

        // GOG clamps out-of-range page numbers to the last page instead of
        // returning an empty list; a page other than the one asked for is
        // treated as empty so paging ends and items aren't duplicated.
        protected static bool IsClampedPage(ImportListResponse importListResponse, int returnedPage)
        {
            var match = Regex.Match(importListResponse.HttpRequest.Url.FullUri, @"[?&]page=(\d+)");
            var requestedPage = match.Success ? int.Parse(match.Groups[1].Value) : 0;

            return requestedPage > 0 && returnedPage > 0 && returnedPage != requestedPage;
        }
    }
}
