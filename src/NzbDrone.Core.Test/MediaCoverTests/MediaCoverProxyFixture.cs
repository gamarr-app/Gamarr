using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaCoverTests
{
    [TestFixture]
    public class MediaCoverProxyFixture : CoreTest<MediaCoverProxy>
    {
        private const string ImageUrl = "https://images.example.com/cover.jpg";

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());
        }

        private string GivenRegisteredUrl()
        {
            var proxied = Subject.RegisterUrl(ImageUrl);

            return proxied.Split('/')[^2];
        }

        [Test]
        public async Task should_return_image_bytes()
        {
            var hash = GivenRegisteredUrl();
            var response = new HttpResponse(new HttpRequest(ImageUrl), new HttpHeader(), new byte[] { 1, 2, 3 }, HttpStatusCode.OK);

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.GetAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync(response);

            var data = await Subject.GetImage(hash);

            data.Should().Equal(1, 2, 3);
        }

        [Test]
        public void should_observe_a_fetch_that_fails_after_the_caller_cancelled()
        {
            var unobserved = new List<Exception>();
            EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, e) =>
            {
                if (e.Exception.InnerException is IOException { Message: "reset after cancel" })
                {
                    unobserved.Add(e.Exception);
                }
            };

            TaskScheduler.UnobservedTaskException += handler;

            try
            {
                CancelThenFail();

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                unobserved.Should().BeEmpty();
            }
            finally
            {
                TaskScheduler.UnobservedTaskException -= handler;
            }
        }

        // Kept out of line so no local keeps the abandoned fetch alive for the GC above.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void CancelThenFail()
        {
            var hash = GivenRegisteredUrl();
            var fetch = new TaskCompletionSource<HttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.GetAsync(It.IsAny<HttpRequest>()))
                .Returns(fetch.Task);

            using var cts = new CancellationTokenSource();

            var image = Subject.GetImage(hash, cts.Token);
            cts.Cancel();

            Assert.CatchAsync<OperationCanceledException>(() => image);

            fetch.SetException(new IOException("reset after cancel"));

            Mocker.GetMock<IHttpClient>().Reset();
        }
    }
}
