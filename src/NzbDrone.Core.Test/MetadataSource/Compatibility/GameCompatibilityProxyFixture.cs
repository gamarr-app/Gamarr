using System;
using System.Net;
using System.Net.Http;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Games;
using NzbDrone.Core.MetadataSource.Compatibility;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.Compatibility
{
    [TestFixture]
    public class GameCompatibilityProxyFixture : CoreTest<GameCompatibilityProxy>
    {
        private const string DeckVerified = "{\"success\":1,\"results\":{\"appid\":1091500,\"resolved_category\":3}}";
        private const string DeckUnknownApp = "{\"success\":1,\"results\":[]}";
        private const string ProtonGold = "{\"tier\":\"gold\",\"trendingTier\":\"platinum\",\"total\":2833}";
        private const string NotFoundPage = "<html><body>Not Found</body></html>";

        private GameCompatibility _previous;

        [SetUp]
        public void Setup()
        {
            _previous = new GameCompatibility
            {
                SteamDeck = SteamDeckCategory.Playable,
                ProtonDb = ProtonDbTier.Silver
            };
        }

        private void GivenResponse(string host, string content, HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Get(It.Is<HttpRequest>(r => r.Url.Host == host)))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), content, statusCode));
        }

        private void GivenFailure(string host, Exception exception)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Get(It.Is<HttpRequest>(r => r.Url.Host == host)))
                  .Throws(exception);
        }

        [Test]
        public void should_read_both_ratings()
        {
            GivenResponse("store.steampowered.com", DeckVerified);
            GivenResponse("www.protondb.com", ProtonGold);

            var result = Subject.GetCompatibility(1091500, null);

            result.SteamDeck.Should().Be(SteamDeckCategory.Verified);
            result.ProtonDb.Should().Be(ProtonDbTier.Gold);
            result.SteamAppId.Should().Be(1091500);
        }

        [Test]
        public void should_not_keep_the_ratings_of_another_app()
        {
            _previous.SteamAppId = 620;
            GivenFailure("store.steampowered.com", new HttpRequestException("no route"));
            GivenResponse("www.protondb.com", ProtonGold);

            var result = Subject.GetCompatibility(1091500, _previous);

            result.SteamDeck.Should().Be(SteamDeckCategory.Unknown);
            result.ProtonDb.Should().Be(ProtonDbTier.Gold);
        }

        [Test]
        public void should_clear_ratings_the_sources_do_not_have()
        {
            GivenResponse("store.steampowered.com", DeckUnknownApp);
            GivenResponse("www.protondb.com", NotFoundPage, HttpStatusCode.NotFound);

            var result = Subject.GetCompatibility(999999999, _previous);

            result.SteamDeck.Should().Be(SteamDeckCategory.Unknown);
            result.ProtonDb.Should().Be(ProtonDbTier.None);
        }

        [Test]
        public void should_keep_previous_rating_of_the_source_that_failed()
        {
            GivenFailure("store.steampowered.com", new HttpRequestException("no route"));
            GivenResponse("www.protondb.com", ProtonGold);

            var result = Subject.GetCompatibility(1091500, _previous);

            result.SteamDeck.Should().Be(SteamDeckCategory.Playable);
            result.ProtonDb.Should().Be(ProtonDbTier.Gold);
        }

        [Test]
        public void should_return_previous_ratings_when_both_sources_fail()
        {
            GivenFailure("store.steampowered.com", new WebException("timed out"));
            GivenResponse("www.protondb.com", NotFoundPage);

            Subject.GetCompatibility(1091500, _previous).Should().BeSameAs(_previous);
        }
    }
}
