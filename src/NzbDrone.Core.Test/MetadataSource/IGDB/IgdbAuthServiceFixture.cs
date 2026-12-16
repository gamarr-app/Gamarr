using System;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.IGDB;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.IGDB
{
    [TestFixture]
    public class IgdbAuthServiceFixture : CoreTest<IgdbAuthService>
    {
        private Mock<ICached<IgdbToken>> _cacheMock;

        [SetUp]
        public void Setup()
        {
            _cacheMock = new Mock<ICached<IgdbToken>>();

            Mocker.GetMock<ICacheManager>()
                .Setup(s => s.GetCache<IgdbToken>(It.IsAny<Type>()))
                .Returns(_cacheMock.Object);
        }

        [Test]
        public void should_detect_token_expiry()
        {
            var token = new IgdbToken
            {
                AccessToken = "test_token",
                ExpiresIn = 3600,
                ObtainedAt = DateTime.UtcNow.AddSeconds(-3600)
            };

            token.IsExpired.Should().BeTrue();
        }

        [Test]
        public void should_not_be_expired_when_within_validity()
        {
            var token = new IgdbToken
            {
                AccessToken = "test_token",
                ExpiresIn = 7200,
                ObtainedAt = DateTime.UtcNow
            };

            token.IsExpired.Should().BeFalse();
        }

        [Test]
        public void should_return_null_when_no_credentials()
        {
            _cacheMock.Setup(s => s.Find(It.IsAny<string>()))
                .Returns((IgdbToken)null);

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.IgdbClientId)
                .Returns(string.Empty);

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.IgdbClientSecret)
                .Returns(string.Empty);

            Subject.GetAccessToken().Should().BeNull();

            ExceptionVerification.IgnoreWarns();
            ExceptionVerification.IgnoreErrors();
        }

        [Test]
        public void should_return_cached_token_when_not_expired()
        {
            var cachedToken = new IgdbToken
            {
                AccessToken = "cached_token",
                ExpiresIn = 7200,
                ObtainedAt = DateTime.UtcNow
            };

            _cacheMock.Setup(s => s.Find(It.IsAny<string>()))
                .Returns(cachedToken);

            Subject.GetAccessToken().Should().Be("cached_token");
        }

        [Test]
        public void should_fetch_new_token_when_cache_empty()
        {
            _cacheMock.Setup(s => s.Find(It.IsAny<string>()))
                .Returns((IgdbToken)null);

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.IgdbClientId)
                .Returns("test_client_id");

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.IgdbClientSecret)
                .Returns("test_client_secret");

            var httpResponse = new HttpResponse(new HttpRequest("https://id.twitch.tv/oauth2/token"), new HttpHeader(), "{\"access_token\":\"new_token\",\"expires_in\":7200,\"token_type\":\"bearer\"}");

            Mocker.GetMock<IHttpClient>()
                .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                .Returns(httpResponse);

            var result = Subject.GetAccessToken();

            result.Should().Be("new_token");
            _cacheMock.Verify(s => s.Set("test_client_id:test_client_secret", It.Is<IgdbToken>(t => t.AccessToken == "new_token"), It.IsAny<TimeSpan>()), Times.Once());
        }

        // #186: HttpClient logs the outgoing request (including its query
        // string) at Trace level. client_id/client_secret must travel as
        // form data, not query params, or they land in plaintext in any
        // trace log a user shares for support.
        [Test]
        public void should_not_send_credentials_as_query_params()
        {
            _cacheMock.Setup(s => s.Find(It.IsAny<string>()))
                .Returns((IgdbToken)null);

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.IgdbClientId)
                .Returns("test_client_id");

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.IgdbClientSecret)
                .Returns("test_client_secret");

            HttpRequest capturedRequest = null;

            var httpResponse = new HttpResponse(new HttpRequest("https://id.twitch.tv/oauth2/token"), new HttpHeader(), "{\"access_token\":\"new_token\",\"expires_in\":7200,\"token_type\":\"bearer\"}");

            Mocker.GetMock<IHttpClient>()
                .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                .Callback<HttpRequest>(r => capturedRequest = r)
                .Returns(httpResponse);

            Subject.GetAccessToken();

            capturedRequest.Should().NotBeNull();
            capturedRequest.Url.ToString().Should().NotContain("test_client_id");
            capturedRequest.Url.ToString().Should().NotContain("test_client_secret");
        }

        private void GivenRealCache()
        {
            Mocker.GetMock<ICacheManager>()
                .Setup(s => s.GetCache<IgdbToken>(It.IsAny<Type>()))
                .Returns(new Cached<IgdbToken>());
        }

        private void GivenCredentials(string clientId, string clientSecret)
        {
            Mocker.GetMock<IConfigService>().SetupGet(s => s.IgdbClientId).Returns(clientId);
            Mocker.GetMock<IConfigService>().SetupGet(s => s.IgdbClientSecret).Returns(clientSecret);
        }

        private void GivenNumberedTokens()
        {
            var issued = 0;

            Mocker.GetMock<IHttpClient>()
                .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r =>
                {
                    issued++;
                    return new HttpResponse(r, new HttpHeader(), $"{{\"access_token\":\"token{issued}\",\"expires_in\":7200}}");
                });
        }

        [Test]
        public void should_fetch_new_token_when_credentials_change()
        {
            GivenRealCache();
            GivenNumberedTokens();

            GivenCredentials("first_id", "first_secret");
            Subject.GetAccessToken().Should().Be("token1");
            Subject.GetAccessToken().Should().Be("token1");

            GivenCredentials("second_id", "second_secret");
            Subject.GetAccessToken().Should().Be("token2");
        }

        [Test]
        public void should_fetch_new_token_after_the_cached_one_is_rejected()
        {
            GivenRealCache();
            GivenNumberedTokens();
            GivenCredentials("id", "secret");

            Subject.GetAccessToken().Should().Be("token1");
            Subject.InvalidateAccessToken("token1");
            Subject.GetAccessToken().Should().Be("token2");
        }

        [Test]
        public void should_keep_a_token_that_already_replaced_the_rejected_one()
        {
            GivenRealCache();
            GivenNumberedTokens();
            GivenCredentials("id", "secret");

            Subject.GetAccessToken();
            Subject.InvalidateAccessToken("token1");
            Subject.GetAccessToken().Should().Be("token2");

            Subject.InvalidateAccessToken("token1");
            Subject.GetAccessToken().Should().Be("token2");
        }

        [Test]
        public void should_warn_when_twitch_refuses_the_credentials()
        {
            GivenRealCache();
            GivenCredentials("id", "wrong_secret");

            var request = new HttpRequest("https://id.twitch.tv/oauth2/token");

            Mocker.GetMock<IHttpClient>()
                .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                .Throws(new HttpException(request, new HttpResponse(request, new HttpHeader(), string.Empty, HttpStatusCode.Forbidden)));

            Subject.GetAccessToken().Should().BeNull();

            ExceptionVerification.ExpectedWarns(1);
            ExceptionVerification.ExpectedErrors(1);
        }
    }
}
