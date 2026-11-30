using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.Clients.Sabnzbd;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Download.DownloadClientTests.SabnzbdTests
{
    [TestFixture]
    public class SabnzbdProxyFixture : CoreTest<SabnzbdProxy>
    {
        private SabnzbdSettings _settings;

        [SetUp]
        public void Setup()
        {
            _settings = new SabnzbdSettings
            {
                Host = "127.0.0.1",
                Port = 2222,
                ApiKey = "5c770e3197e4fe763423ee7c392c25d1",
                GameCategory = "games"
            };
        }

        private void GivenResponse(string content)
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.Execute(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), content));
        }

        private void Add()
        {
            Subject.DownloadNzb(new byte[] { 1, 2, 3 }, "release.nzb", "games", 0, _settings);
        }

        [Test]
        public void add_should_throw_refused_when_sab_returns_status_false_with_error()
        {
            GivenResponse("{\"status\": false, \"error\": \"Duplicate NZB\"}");

            var ex = Assert.Throws<DownloadClientRefusedReleaseException>(Add);

            ex.Message.Should().Contain("Duplicate NZB");
        }

        [Test]
        public void add_should_say_plainly_when_sab_gives_no_reason()
        {
            GivenResponse("{\"status\": false, \"error\": \"\"}");

            var ex = Assert.Throws<DownloadClientRefusedReleaseException>(Add);

            ex.Message.Should().Contain("no reason");
            ex.Message.TrimEnd().Should().NotEndWith(":");
        }

        [Test]
        public void add_should_throw_refused_for_plain_text_error()
        {
            GivenResponse("error: NZB file is empty");

            var ex = Assert.Throws<DownloadClientRefusedReleaseException>(Add);

            ex.Message.Should().Contain("NZB file is empty");
        }

        [Test]
        public void add_should_keep_authentication_errors()
        {
            GivenResponse("{\"status\": false, \"error\": \"API Key Incorrect\"}");

            Assert.Throws<SabnzbdAuthenticationException>(Add);
        }

        [Test]
        public void add_should_return_response_on_success()
        {
            GivenResponse("{\"status\": true, \"nzo_ids\": [\"SABnzbd_nzo_abc\"]}");

            var response = Subject.DownloadNzb(new byte[] { 1 }, "release.nzb", "games", 0, _settings);

            response.Status.Should().BeTrue();
        }

        [Test]
        public void non_add_error_without_reason_should_not_end_in_colon()
        {
            GivenResponse("{\"status\": false, \"error\": \"\"}");

            var ex = Assert.Throws<DownloadClientException>(() => Subject.GetVersion(_settings));

            ex.Should().NotBeOfType<DownloadClientRefusedReleaseException>();
            ex.Message.TrimEnd().Should().NotEndWith(":");
        }
    }
}
