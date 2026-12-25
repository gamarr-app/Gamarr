using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Notifications.RomM;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.NotificationTests.RomM
{
    [TestFixture]
    public class RomMProxyFixture : CoreTest<RomMProxy>
    {
        private RomMSettings _settings;
        private List<HttpRequest> _requests;

        [SetUp]
        public void SetUp()
        {
            _settings = new RomMSettings
            {
                Host = "localhost",
                Port = 8080,
                UrlBase = "/romm",
                AccessToken = "rmm_token"
            };

            _requests = new List<HttpRequest>();

            Mocker.GetMock<ILocalizationService>()
                  .Setup(s => s.GetLocalizedString(It.IsAny<string>()))
                  .Returns<string>(key => key);

            Mocker.GetMock<ILocalizationService>()
                  .Setup(s => s.GetLocalizedString(It.IsAny<string>(), It.IsAny<Dictionary<string, object>>()))
                  .Returns<string, Dictionary<string, object>>((key, _) => key);
        }

        private void GivenResponse(string resource, HttpStatusCode statusCode, string content = "")
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith(resource))))
                  .Returns<HttpRequest>(request =>
                  {
                      _requests.Add(request);

                      return new HttpResponse(request, new HttpHeader(), content, statusCode);
                  });
        }

        private void GivenHttpError(string resource, HttpStatusCode statusCode)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith(resource))))
                  .Returns<HttpRequest>(request => throw new HttpException(request, new HttpResponse(request, new HttpHeader(), "", statusCode)));
        }

        private void GivenVersion(string version)
        {
            GivenResponse("/api/heartbeat", HttpStatusCode.OK, "{\"SYSTEM\":{\"VERSION\":\"" + version + "\"}}");
        }

        [Test]
        public void should_request_a_quick_scan_with_the_access_token()
        {
            GivenResponse("/api/tasks/scan", HttpStatusCode.Accepted);

            Subject.StartQuickScan(_settings).Should().BeTrue();

            var request = _requests.Should().ContainSingle().Subject;

            request.Method.Should().Be(HttpMethod.Post);
            request.Url.FullUri.Should().Be("http://localhost:8080/romm/api/tasks/scan");
            request.Headers.GetSingleValue("Authorization").Should().Be("Bearer rmm_token");
            JObject.Parse(Encoding.UTF8.GetString(request.ContentData))["type"].ToString().Should().Be("quick");
        }

        [Test]
        public void should_report_a_scan_already_in_flight()
        {
            GivenResponse("/api/tasks/scan", HttpStatusCode.Conflict);

            Subject.StartQuickScan(_settings).Should().BeFalse();
        }

        [Test]
        public void should_throw_when_scan_request_is_redirected()
        {
            GivenResponse("/api/tasks/scan", HttpStatusCode.MovedPermanently);

            Assert.Throws<RomMException>(() => Subject.StartQuickScan(_settings));
        }

        [TestCase("5.4.0")]
        [TestCase("5.5.0-beta.1")]
        [TestCase("development")]
        public void should_pass_test_with_supported_version_and_permission(string version)
        {
            GivenVersion(version);
            GivenResponse("/api/tasks", HttpStatusCode.OK, "{}");

            Subject.Test(_settings).Should().BeNull();
        }

        [Test]
        public void should_fail_test_when_romm_is_too_old()
        {
            GivenVersion("5.3.2");

            var failure = Subject.Test(_settings);

            failure.PropertyName.Should().Be("Host");
            failure.ErrorMessage.Should().Be("NotificationsRomMValidationUnsupportedVersion");
        }

        [TestCase(HttpStatusCode.Unauthorized, "NotificationsRomMValidationInvalidAccessToken")]
        [TestCase(HttpStatusCode.Forbidden, "NotificationsRomMValidationMissingPermission")]
        public void should_fail_test_when_token_is_refused(HttpStatusCode statusCode, string message)
        {
            GivenVersion("5.5.2");
            GivenHttpError("/api/tasks", statusCode);

            var failure = Subject.Test(_settings);

            failure.PropertyName.Should().Be("AccessToken");
            failure.ErrorMessage.Should().Be(message);

            ExceptionVerification.ExpectedWarns(1);
        }

        [TestCase("<html></html>")]
        [TestCase("{}")]
        public void should_fail_test_when_server_is_not_romm(string content)
        {
            GivenResponse("/api/heartbeat", HttpStatusCode.OK, content);

            var failure = Subject.Test(_settings);

            failure.PropertyName.Should().Be("Host");
            failure.ErrorMessage.Should().Be("NotificationsValidationUnableToConnect");

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_fail_test_when_server_is_unreachable()
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Throws(new HttpRequestException("Connection refused"));

            var failure = Subject.Test(_settings);

            failure.PropertyName.Should().Be("Host");

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
