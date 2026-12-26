using System;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.ImportLists.Gog;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.ImportLists.GogWishlist
{
    public class GogWishlistImport : GogImportListBase<GogWishlistSettings>
    {
        public override string Name => "GOG Wishlist";

        public override TimeSpan MinRefreshInterval => TimeSpan.FromHours(6);

        // GOG wishlist pages contain 100 products
        public override int PageSize => 100;

        public GogWishlistImport(IGogGameResolver gogGameResolver,
                                 IHttpClient httpClient,
                                 IImportListStatusService importListStatusService,
                                 IConfigService configService,
                                 IParsingService parsingService,
                                 Logger logger)
            : base(gogGameResolver, httpClient, importListStatusService, configService, parsingService, logger)
        {
        }

        public override IImportListRequestGenerator GetRequestGenerator()
        {
            return new GogWishlistRequestGenerator
            {
                Settings = Settings,
                Logger = _logger
            };
        }

        public override IParseImportListResponse GetParser()
        {
            return new GogWishlistParser();
        }
    }
}
