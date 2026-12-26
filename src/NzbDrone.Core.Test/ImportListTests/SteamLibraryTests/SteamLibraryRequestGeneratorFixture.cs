using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.ImportLists.SteamLibrary;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ImportListTests.SteamLibraryTests
{
    [TestFixture]
    public class SteamLibraryRequestGeneratorFixture : CoreTest<SteamLibraryRequestGenerator>
    {
        [SetUp]
        public void Setup()
        {
            Subject.Settings = new SteamLibrarySettings { SteamUserId = "chandra", SteamApiKey = "key" };
            Subject.HttpClient = Mocker.GetMock<IHttpClient>().Object;
            Subject.Logger = TestLogger;
        }

        [Test]
        public void should_resolve_vanity_url_when_profile_xml_is_malformed()
        {
            const string content = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><profile><steamID64>76561198000000002</steamID64><summary>Tom &amp Jerry &nbsp; R&D</summary></profile>";

            Mocker.GetMock<IHttpClient>()
                  .Setup(o => o.Get(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), content, HttpStatusCode.OK));

            Subject.GetGames().GetAllTiers().Single().Single().Url.FullUri.Should().Contain("steamid=76561198000000002");
        }
    }
}
