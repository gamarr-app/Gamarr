using System;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.Clients.DownloadStation;
using NzbDrone.Core.Download.Clients.DownloadStation.Proxies;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Download.DownloadClientTests.DownloadStationTests
{
    [TestFixture]
    public class DownloadStationTaskProxyV2Fixture : CoreTest<DownloadStationTaskProxyV2>
    {
        private const string ApiInfoJson = "{\"success\":true,\"data\":{" +
            "\"SYNO.API.Auth\":{\"path\":\"auth.cgi\",\"minVersion\":1,\"maxVersion\":6}," +
            "\"SYNO.DownloadStation2.Task\":{\"path\":\"entry.cgi\",\"minVersion\":1,\"maxVersion\":2}}}";

        private const string LoginJson = "{\"success\":true,\"data\":{\"sid\":\"sid1\"}}";

        private DownloadStationSettings _settings;
        private string _detailJson;
        private string _transferJson;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());

            _settings = new DownloadStationSettings
            {
                Host = "127.0.0.1",
                Port = 5000,
                Username = "admin",
                Password = "pass"
            };

            Mocker.GetMock<IHttpClient>()
                  .Setup(s => s.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(Respond);
        }

        private HttpResponse Respond(HttpRequest request)
        {
            var url = request.Url.FullUri;
            string content;

            if (url.Contains("method=query"))
            {
                content = ApiInfoJson;
            }
            else if (url.Contains("method=login"))
            {
                content = LoginJson;
            }
            else if (url.Contains("method=list"))
            {
                content = url.Contains("additional=transfer") ? _transferJson : _detailJson;
            }
            else
            {
                throw new InvalidOperationException("Unexpected request " + url);
            }

            return new HttpResponse(request, new HttpHeader(), content, HttpStatusCode.OK);
        }

        private static string TaskList(string additional, params string[] ids)
        {
            var tasks = ids.Select(id => $"{{\"id\":\"{id}\",\"title\":\"{id}\",\"type\":\"bt\",\"size\":1,\"status\":2,\"additional\":{{\"{additional}\":{{}}}}}}");

            return $"{{\"success\":true,\"data\":{{\"offset\":0,\"total\":{ids.Length},\"task\":[{string.Join(",", tasks)}]}}}}";
        }

        [Test]
        public void should_throw_when_the_task_list_cannot_be_read()
        {
            _detailJson = "{\"success\":false,\"error\":{\"code\":520}}";

            Assert.Throws<DownloadClientException>(() => Subject.GetTasks(_settings));

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_return_no_tasks_when_the_task_list_is_empty()
        {
            _detailJson = TaskList("detail");

            Subject.GetTasks(_settings).Should().BeEmpty();
        }

        [Test]
        public void should_skip_a_task_removed_between_the_two_requests()
        {
            _detailJson = TaskList("detail", "kept", "removed");
            _transferJson = TaskList("transfer", "kept");

            Subject.GetTasks(_settings).Select(t => t.Id).Should().Equal("kept");
        }
    }
}
