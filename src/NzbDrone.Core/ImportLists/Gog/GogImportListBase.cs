using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.ImportLists.ImportListGames;
using NzbDrone.Core.Parser;
using NzbDrone.Core.ThingiProvider;

namespace NzbDrone.Core.ImportLists.Gog
{
    /// <summary>
    /// What the lists read from a public GOG profile share: each page holds GOG
    /// products, which are resolved to games Gamarr knows.
    /// </summary>
    public abstract class GogImportListBase<TSettings> : HttpImportListBase<TSettings>
        where TSettings : IProviderConfig, new()
    {
        private readonly IGogGameResolver _gogGameResolver;

        public override ImportListType ListType => ImportListType.GOG;

        protected GogImportListBase(IGogGameResolver gogGameResolver,
                                    IHttpClient httpClient,
                                    IImportListStatusService importListStatusService,
                                    IConfigService configService,
                                    IParsingService parsingService,
                                    Logger logger)
            : base(httpClient, importListStatusService, configService, parsingService, logger)
        {
            _gogGameResolver = gogGameResolver;
        }

        protected override IList<ImportListGame> FetchPage(ImportListRequest request, IParseImportListResponse parser)
        {
            var response = FetchImportListResponse(request);
            var products = ((GogProductParser)parser).ParseProducts(response);

            return _gogGameResolver.ResolveGames(products).ToList();
        }

        protected override bool IsValidItem(ImportListGame listItem)
        {
            // Sync can only process games identified by IGDB or Steam ids;
            // GOG products the resolver couldn't map are dropped here.
            return listItem.IgdbId > 0 || listItem.SteamAppId > 0;
        }
    }
}
