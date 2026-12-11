using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Queue;
using NzbDrone.Test.Common;
using Gamarr.Api.V3.Queue;
using Gamarr.Http.REST;

namespace NzbDrone.Api.Test.v3.Queue
{
    [TestFixture]
    public class QueueControllerFixture : TestBase<QueueController>
    {
        private Mock<IDownloadClient> _downloadClient;
        private Dictionary<int, TrackedDownload> _tracked;

        [SetUp]
        public void Setup()
        {
            _downloadClient = new Mock<IDownloadClient>();
            _tracked = new Dictionary<int, TrackedDownload>();

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat>());

            Mocker.GetMock<IProvideDownloadClient>()
                  .Setup(s => s.Get(1))
                  .Returns(_downloadClient.Object);

            Mocker.GetMock<IQueueService>()
                  .Setup(s => s.Find(It.IsAny<int>()))
                  .Returns<int>(id => new NzbDrone.Core.Queue.Queue { Id = id, DownloadId = "hash" + id });

            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find(It.IsAny<string>()))
                  .Returns<string>(downloadId => _tracked.Values.Single(t => t.DownloadItem.DownloadId == downloadId));
        }

        private void GivenTracked(int queueId)
        {
            _tracked[queueId] = new TrackedDownload
            {
                DownloadClient = 1,
                DownloadItem = new DownloadClientItem { DownloadId = "hash" + queueId }
            };
        }

        private void GivenClientFails(int queueId, Exception exception)
        {
            _downloadClient.Setup(s => s.RemoveItem(It.Is<DownloadClientItem>(i => i.DownloadId == "hash" + queueId), true))
                           .Throws(exception);
        }

        private static QueueBulkResource Ids(params int[] ids)
        {
            return new QueueBulkResource { Ids = ids.ToList() };
        }

        [Test]
        public void bulk_remove_should_untrack_items_removed_before_a_failing_one_and_still_process_the_rest()
        {
            GivenTracked(1);
            GivenTracked(2);
            GivenTracked(3);
            var failure = new DownloadClientException("client unreachable");
            GivenClientFails(2, failure);

            var thrown = Assert.Throws<DownloadClientException>(() => Subject.RemoveMany(Ids(1, 2, 3)));

            thrown.Should().BeSameAs(failure);

            _downloadClient.Verify(s => s.RemoveItem(It.IsAny<DownloadClientItem>(), true), Times.Exactly(3));

            Mocker.GetMock<ITrackedDownloadService>()
                  .Verify(s => s.StopTracking(It.Is<List<string>>(l => l.SequenceEqual(new[] { "hash1", "hash3" }))), Times.Once());
        }

        [Test]
        public void bulk_remove_should_report_every_failure_when_several_items_fail()
        {
            GivenTracked(1);
            GivenTracked(2);
            GivenClientFails(1, new DownloadClientException("first"));
            GivenClientFails(2, new DownloadClientException("second"));

            var thrown = Assert.Throws<AggregateException>(() => Subject.RemoveMany(Ids(1, 2)));

            thrown.InnerExceptions.Should().HaveCount(2);

            Mocker.GetMock<ITrackedDownloadService>()
                  .Verify(s => s.StopTracking(It.IsAny<List<string>>()), Times.Never());
        }

        [Test]
        public void bulk_remove_should_untrack_everything_when_nothing_fails()
        {
            GivenTracked(1);
            GivenTracked(2);

            Subject.RemoveMany(Ids(1, 2));

            Mocker.GetMock<ITrackedDownloadService>()
                  .Verify(s => s.StopTracking(It.Is<List<string>>(l => l.SequenceEqual(new[] { "hash1", "hash2" }))), Times.Once());
        }

        [Test]
        public void single_remove_should_remove_from_the_client_and_untrack_the_item()
        {
            GivenTracked(1);

            Subject.RemoveAction(1);

            _downloadClient.Verify(s => s.RemoveItem(It.Is<DownloadClientItem>(i => i.DownloadId == "hash1"), true), Times.Once());

            Mocker.GetMock<ITrackedDownloadService>()
                  .Verify(s => s.StopTracking(It.Is<List<string>>(l => l.SequenceEqual(new[] { "hash1" }))), Times.Once());
        }

        [Test]
        public void single_remove_should_report_the_client_failure_and_keep_tracking_the_item()
        {
            GivenTracked(1);
            var failure = new DownloadClientException("client unreachable");
            GivenClientFails(1, failure);

            var thrown = Assert.Throws<DownloadClientException>(() => Subject.RemoveAction(1));

            thrown.Should().BeSameAs(failure);

            Mocker.GetMock<ITrackedDownloadService>()
                  .Verify(s => s.StopTracking(It.IsAny<List<string>>()), Times.Never());
        }

        [Test]
        public void single_remove_should_throw_not_found_for_an_unknown_queue_id()
        {
            Mocker.GetMock<IQueueService>()
                  .Setup(s => s.Find(7))
                  .Returns((NzbDrone.Core.Queue.Queue)null);

            Assert.Throws<NotFoundException>(() => Subject.RemoveAction(7));
        }

        [Test]
        public void single_and_bulk_remove_should_both_untrack_an_item_that_could_not_be_ignored()
        {
            // IgnoreDownload returns false for a download that belongs to no known game (the
            // mock's default). The item still leaves tracking on both endpoints.
            GivenTracked(1);
            GivenTracked(2);

            Subject.RemoveAction(1, removeFromClient: false);
            Subject.RemoveMany(Ids(2), removeFromClient: false);

            Mocker.GetMock<IIgnoredDownloadService>()
                  .Verify(s => s.IgnoreDownload(It.IsAny<TrackedDownload>()), Times.Exactly(2));

            Mocker.GetMock<ITrackedDownloadService>()
                  .Verify(s => s.StopTracking(It.Is<List<string>>(l => l.SequenceEqual(new[] { "hash1" }))), Times.Once());

            Mocker.GetMock<ITrackedDownloadService>()
                  .Verify(s => s.StopTracking(It.Is<List<string>>(l => l.SequenceEqual(new[] { "hash2" }))), Times.Once());
        }
    }
}
