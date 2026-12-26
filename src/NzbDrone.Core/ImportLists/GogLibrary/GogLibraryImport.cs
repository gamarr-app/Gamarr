using System;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.ImportLists.Gog;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.ImportLists.GogLibrary
{
    public class GogLibraryImport : GogImportListBase<GogLibrarySettings>
    {
        public override string Name => "GOG Library";

        public override TimeSpan MinRefreshInterval => TimeSpan.FromHours(12);

        // GOG games/stats pages contain 50 games
        public override int PageSize => 50;

        public GogLibraryImport(IGogGameResolver gogGameResolver,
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
            return new GogLibraryRequestGenerator
            {
                Settings = Settings,
                Logger = _logger
            };
        }

        public override IParseImportListResponse GetParser()
        {
            return new GogLibraryParser();
        }
    }
}
