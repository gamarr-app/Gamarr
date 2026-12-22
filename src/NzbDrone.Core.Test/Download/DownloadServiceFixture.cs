using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Download
{
    [TestFixture]
    public class DownloadServiceFixture : CoreTest<DownloadService>
    {
        private RemoteGame _parseResult;
        private List<IDownloadClient> _downloadClients;
        [SetUp]
        public void Setup()
        {
            _downloadClients = new List<IDownloadClient>();

            Mocker.GetMock<IProvideDownloadClient>()
                .Setup(v => v.GetDownloadClients(It.IsAny<bool>()))
                .Returns(_downloadClients);

            Mocker.GetMock<IProvideDownloadClient>()
                .Setup(v => v.GetDownloadClient(It.IsAny<DownloadProtocol>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<HashSet<int>>()))
                .Returns<DownloadProtocol, int, bool, HashSet<int>>((v, i, f, t) => _downloadClients.FirstOrDefault(d => d.Protocol == v));

            var releaseInfo = Builder<ReleaseInfo>.CreateNew()
                .With(v => v.DownloadProtocol = DownloadProtocol.Usenet)
                .With(v => v.DownloadUrl = "http://test.site/download1.ext")
                .Build();

            _parseResult = Builder<RemoteGame>.CreateNew()
                   .With(c => c.Game = Builder<Game>.CreateNew().Build())
                   .With(c => c.Release = releaseInfo)
                   .With(c => c.ReleaseSource = ReleaseSourceType.Rss)
                   .Build();

            Mocker.GetMock<IIndexerStatusService>()
                  .Setup(v => v.GetBlockedProviders())
                  .Returns(new List<IndexerStatus>());
        }

        private void WithBlockedIndexer(int indexerId)
        {
            Mocker.GetMock<IIndexerStatusService>()
                  .Setup(v => v.GetBlockedProviders())
                  .Returns(new List<IndexerStatus>
                  {
                      new IndexerStatus
                      {
                          ProviderId = indexerId,
                          DisabledTill = DateTime.UtcNow.AddHours(1)
                      }
                  });
        }

        private Mock<IDownloadClient> WithUsenetClient()
        {
            var mock = new Mock<IDownloadClient>(MockBehavior.Default);
            mock.SetupGet(s => s.Definition).Returns(Builder<IndexerDefinition>.CreateNew().Build());

            _downloadClients.Add(mock.Object);

            mock.SetupGet(v => v.Protocol).Returns(DownloadProtocol.Usenet);

            return mock;
        }

        private Mock<IDownloadClient> WithTorrentClient()
        {
            var mock = new Mock<IDownloadClient>(MockBehavior.Default);
            mock.SetupGet(s => s.Definition).Returns(Builder<IndexerDefinition>.CreateNew().Build());

            _downloadClients.Add(mock.Object);

            mock.SetupGet(v => v.Protocol).Returns(DownloadProtocol.Torrent);

            return mock;
        }

        [Test]
        public async Task Download_report_should_publish_on_grab_event()
        {
            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()));

            await Subject.DownloadReport(_parseResult, null);

            VerifyEventPublished<GameGrabbedEvent>();
        }

        [Test]
        public async Task Download_report_should_grab_using_client()
        {
            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()));

            await Subject.DownloadReport(_parseResult, null);

            mock.Verify(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Once());
        }

        [Test]
        public void Download_report_should_not_publish_on_failed_grab_event()
        {
            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Throws(new WebException());

            Assert.ThrowsAsync<WebException>(async () => await Subject.DownloadReport(_parseResult, null));

            VerifyEventNotPublished<GameGrabbedEvent>();
        }

        [Test]
        public void Download_report_should_trigger_indexer_backoff_on_indexer_error()
        {
            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Callback<RemoteGame, IIndexer>((v, indexer) =>
                {
                    throw new ReleaseDownloadException(v.Release, "Error", new WebException());
                });

            Assert.ThrowsAsync<ReleaseDownloadException>(async () => await Subject.DownloadReport(_parseResult, null));

            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void Download_report_should_trigger_indexer_backoff_on_http429_with_long_time()
        {
            var request = new HttpRequest("http://my.indexer.com");
            var response = new HttpResponse(request, new HttpHeader(), Array.Empty<byte>(), (HttpStatusCode)429);
            response.Headers["Retry-After"] = "300";

            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Callback<RemoteGame, IIndexer>((v, indexer) =>
                {
                    throw new ReleaseDownloadException(v.Release, "Error", new TooManyRequestsException(request, response));
                });

            Assert.ThrowsAsync<ReleaseDownloadException>(async () => await Subject.DownloadReport(_parseResult, null));

            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(), TimeSpan.FromMinutes(5.0), true), Times.Once());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void Download_report_should_trigger_indexer_backoff_on_http429_based_on_date()
        {
            var request = new HttpRequest("http://my.indexer.com");
            var response = new HttpResponse(request, new HttpHeader(), Array.Empty<byte>(), (HttpStatusCode)429);
            response.Headers["Retry-After"] = DateTime.UtcNow.AddSeconds(300).ToString("r");

            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Callback<RemoteGame, IIndexer>((v, indexer) =>
                {
                    throw new ReleaseDownloadException(v.Release, "Error", new TooManyRequestsException(request, response));
                });

            Assert.ThrowsAsync<ReleaseDownloadException>(async () => await Subject.DownloadReport(_parseResult, null));

            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(),
                    It.IsInRange<TimeSpan>(TimeSpan.FromMinutes(4.9), TimeSpan.FromMinutes(5.1), Moq.Range.Inclusive),
                    true), Times.Once());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void Download_report_should_not_trigger_indexer_backoff_on_downloadclient_error()
        {
            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Throws(new DownloadClientException("Some Error"));

            Assert.ThrowsAsync<DownloadClientException>(async () => await Subject.DownloadReport(_parseResult, null));

            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void Download_report_should_turn_a_client_refusal_into_a_rejected_release()
        {
            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Throws(new DownloadClientRefusedReleaseException("Download client failed to add torrent"));

            var ex = Assert.ThrowsAsync<DownloadClientRejectedReleaseException>(async () => await Subject.DownloadReport(_parseResult, null));

            ex.Message.Should().Contain("refused the release");
            ex.Release.Should().BeSameAs(_parseResult.Release);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void Download_report_should_not_trigger_indexer_backoff_on_indexer_404_error()
        {
            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Callback<RemoteGame, IIndexer>((v, indexer) =>
                {
                    throw new ReleaseUnavailableException(v.Release, "Error", new WebException());
                });

            Assert.ThrowsAsync<ReleaseUnavailableException>(async () => await Subject.DownloadReport(_parseResult, null));

            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void Download_report_should_use_minimum_backoff_on_http429_without_retry_after()
        {
            var request = new HttpRequest("http://my.indexer.com");
            var response = new HttpResponse(request, new HttpHeader(), Array.Empty<byte>(), (HttpStatusCode)429);

            var mock = WithUsenetClient();
            mock.Setup(s => s.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()))
                .Callback<RemoteGame, IIndexer>((v, indexer) =>
                {
                    throw new ReleaseDownloadException(v.Release, "Error", new TooManyRequestsException(request, response));
                });

            Assert.ThrowsAsync<ReleaseDownloadException>(async () => await Subject.DownloadReport(_parseResult, null));

            // Prowlarr's grab-limit 429 carries no Retry-After. Passing the resulting TimeSpan.Zero
            // through made this an ordinary escalating failure that the next successful search
            // wiped out via RecordSuccess, so the back-off never survived one RSS cycle.
            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(), TimeSpan.FromHours(1), false), Times.Once());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_grab_from_a_blocked_indexer()
        {
            var mock = WithUsenetClient();

            WithBlockedIndexer(_parseResult.Release.IndexerId);

            Assert.ThrowsAsync<IndexerBlockedException>(async () => await Subject.DownloadReport(_parseResult, null));

            mock.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Never());
            VerifyEventNotPublished<GameGrabbedEvent>();

            // A skipped grab has to be findable without turning on trace logging.
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_record_another_indexer_failure_when_the_grab_was_skipped()
        {
            WithUsenetClient();
            WithBlockedIndexer(_parseResult.Release.IndexerId);

            Assert.ThrowsAsync<IndexerBlockedException>(async () => await Subject.DownloadReport(_parseResult, null));

            // Nothing was sent, so there is nothing new to hold against the indexer. Recording one
            // here would push the expiry out every cycle and the block would never lift.
            Mocker.GetMock<IIndexerStatusService>()
                .Verify(v => v.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>(), It.IsAny<bool>()), Times.Never());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public async Task should_still_grab_a_magnet_only_release_from_a_blocked_indexer()
        {
            var mock = WithTorrentClient();

            _parseResult.Release = Builder<TorrentInfo>.CreateNew()
                .With(v => v.DownloadProtocol = DownloadProtocol.Torrent)
                .With(v => v.DownloadUrl = null)
                .With(v => v.MagnetUrl = "magnet:?xt=urn:btih:1234")
                .With(v => v.IndexerId = 1)
                .Build();

            WithBlockedIndexer(_parseResult.Release.IndexerId);

            await Subject.DownloadReport(_parseResult, null);

            // A magnet never touches the indexer, so its failure state cannot stop the grab. This
            // is the manual-push recovery route and it is reached for precisely when an indexer is
            // failing; BlockedIndexerSpecification makes the same exception on the decision side.
            mock.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Once());
            VerifyEventPublished<GameGrabbedEvent>();
        }

        [Test]
        public async Task should_still_grab_a_pushed_release_from_a_blocked_indexer()
        {
            var mock = WithUsenetClient();

            _parseResult.ReleaseSource = ReleaseSourceType.ReleasePush;

            WithBlockedIndexer(_parseResult.Release.IndexerId);

            await Subject.DownloadReport(_parseResult, null);

            // The release has a download url, so it is not magnet-only: it is the push itself
            // that exempts it, in step with BlockedIndexerSpecification on the decision side.
            mock.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Once());
            VerifyEventPublished<GameGrabbedEvent>();
        }

        [Test]
        public async Task should_grab_when_a_different_indexer_is_blocked()
        {
            var mock = WithUsenetClient();

            WithBlockedIndexer(_parseResult.Release.IndexerId + 1);

            await Subject.DownloadReport(_parseResult, null);

            mock.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Once());
            VerifyEventPublished<GameGrabbedEvent>();
        }

        [Test]
        public void should_not_attempt_download_if_client_isnt_configured()
        {
            Assert.ThrowsAsync<DownloadClientUnavailableException>(async () => await Subject.DownloadReport(_parseResult, null));

            Mocker.GetMock<IDownloadClient>().Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Never());
            VerifyEventNotPublished<GameGrabbedEvent>();
        }

        [Test]
        public async Task should_attempt_download_even_if_client_is_disabled()
        {
            var mockUsenet = WithUsenetClient();

            Mocker.GetMock<IDownloadClientStatusService>()
                  .Setup(v => v.GetBlockedProviders())
                  .Returns(new List<DownloadClientStatus>
                  {
                      new DownloadClientStatus
                      {
                          ProviderId = _downloadClients.First().Definition.Id,
                          DisabledTill = DateTime.UtcNow.AddHours(3)
                      }
                  });

            await Subject.DownloadReport(_parseResult, null);

            Mocker.GetMock<IDownloadClientStatusService>().Verify(c => c.GetBlockedProviders(), Times.Never());
            mockUsenet.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Once());
            VerifyEventPublished<GameGrabbedEvent>();
        }

        [Test]
        public async Task should_send_download_to_correct_usenet_client()
        {
            var mockTorrent = WithTorrentClient();
            var mockUsenet = WithUsenetClient();

            await Subject.DownloadReport(_parseResult, null);

            mockTorrent.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Never());
            mockUsenet.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Once());
        }

        [Test]
        public async Task should_send_download_to_correct_torrent_client()
        {
            var mockTorrent = WithTorrentClient();
            var mockUsenet = WithUsenetClient();

            _parseResult.Release.DownloadProtocol = DownloadProtocol.Torrent;

            await Subject.DownloadReport(_parseResult, null);

            mockTorrent.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Once());
            mockUsenet.Verify(c => c.Download(It.IsAny<RemoteGame>(), It.IsAny<IIndexer>()), Times.Never());
        }
    }
}
