using System.Collections.Generic;
using System.Net;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.IGDB;
using NzbDrone.Core.MetadataSource.IGDB.Resource;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.IGDB
{
    [TestFixture]
    public class IgdbExternalGameResourceFixture : CoreTest<TestableIgdbProxy>
    {
        [TestCase("{\"external_game_source\":1,\"uid\":\"620\"}", 620)]
        [TestCase("{\"category\":1,\"uid\":\"620\"}", 620)]
        [TestCase("{\"external_game_source\":5,\"uid\":\"620\"}", null)]
        [TestCase("{\"external_game_source\":1,\"uid\":\"portal-2\"}", null)]
        [TestCase("{\"uid\":\"620\"}", null)]
        public void should_read_the_steam_app_id_of_a_steam_entry(string json, int? expected)
        {
            JsonConvert.DeserializeObject<IgdbExternalGameResource>(json).GetSteamAppId().Should().Be(expected);
        }

        [TestCase("[{\"external_game_source\":1,\"uid\":\"659\"},{\"external_game_source\":1,\"uid\":\"620\"},{\"external_game_source\":5,\"uid\":\"3\"}]", 620)]
        [TestCase("[{\"external_game_source\":5,\"uid\":\"3\"}]", 0)]
        [TestCase("[]", 0)]
        public void should_link_the_original_steam_app_without_taking_it_as_identity(string externalGames, int expected)
        {
            Mocker.GetMock<IIgdbAuthService>()
                  .Setup(s => s.GetAccessToken())
                  .Returns("valid-token");

            var json = $"[{{\"id\":72,\"name\":\"Portal 2\",\"external_games\":{externalGames}}}]";
            var headers = new HttpHeader { ContentType = "application/json" };
            var response = new HttpResponse(new HttpRequest("https://api.igdb.com/v4/games"), headers, json, HttpStatusCode.OK);

            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Post<List<IgdbGameResource>>(It.IsAny<HttpRequest>()))
                  .Returns(new HttpResponse<List<IgdbGameResource>>(response));

            var result = Subject.GetGameInfoByIgdbId(72);

            result.LinkedSteamAppId.Should().Be(expected);
            result.SteamAppId.Should().Be(0);
        }
    }
}
