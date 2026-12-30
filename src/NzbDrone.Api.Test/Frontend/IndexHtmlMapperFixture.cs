using System;
using System.IO;
using FluentAssertions;
using Gamarr.Http.Frontend.Mappers;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Configuration;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test.Frontend
{
    [TestFixture]
    public class IndexHtmlMapperFixture : TestBase
    {
        private const string UrlBase = "/gamarr";
        private const string HashedPath = "/hashed.ico";

        private Mock<IDiskProvider> _diskProvider;
        private IndexHtmlMapper _subject;
        private string _html;

        [SetUp]
        public void Setup()
        {
            var appFolderInfo = new Mock<IAppFolderInfo>();
            appFolderInfo.SetupGet(a => a.StartUpFolder).Returns(Path.GetTempPath());

            var configFileProvider = new Mock<IConfigFileProvider>();
            configFileProvider.SetupGet(c => c.UiFolder).Returns("UI");
            configFileProvider.SetupGet(c => c.UrlBase).Returns(UrlBase);

            var cacheBreaker = new Mock<ICacheBreakerProvider>();
            cacheBreaker.Setup(c => c.AddCacheBreakerToPath(It.IsAny<string>()))
                        .Returns<string>(p => p);
            cacheBreaker.Setup(c => c.AddCacheBreakerToPath(HashedPath))
                        .Returns(HashedPath + "?h=abc");

            _diskProvider = new Mock<IDiskProvider>();
            _diskProvider.Setup(d => d.FileExists(It.IsAny<string>(), It.IsAny<StringComparison>()))
                         .Returns(true);
            _diskProvider.Setup(d => d.ReadAllText(It.IsAny<string>()))
                         .Returns(() => _html);

            _subject = new IndexHtmlMapper(appFolderInfo.Object,
                                           _diskProvider.Object,
                                           configFileProvider.Object,
                                           new Lazy<ICacheBreakerProvider>(() => cacheBreaker.Object),
                                           TestLogger);
        }

        private string Render(string html)
        {
            _html = html;

            var result = _subject.GetResponse("/").GetAwaiter().GetResult();

            result.Should().BeOfType<FileStreamResult>();

            using (var reader = new StreamReader(((FileStreamResult)result).FileStream))
            {
                return reader.ReadToEnd();
            }
        }

        [Test]
        public void should_prefix_quoted_asset_urls_with_url_base()
        {
            var output = Render("<link href=\"/Content/styles.css\" rel=\"stylesheet\"><script src=\"/index-abc123.js\" data-no-hash></script>");

            output.Should().Contain("href=\"/gamarr/Content/styles.css\"");
            output.Should().Contain("src=\"/gamarr/index-abc123.js\"");
        }

        [Test]
        public void should_prefix_unquoted_asset_urls_with_url_base()
        {
            // What a minifier that drops attribute quotes produces.
            var output = Render("<link rel=icon type=image/png href=/Content/Images/Icons/favicon-32x32.png><link href=/Content/styles.css rel=stylesheet><script src=/vendor-abc123.js data-no-hash></script><script src=/index-abc123.js data-no-hash></script>");

            output.Should().Contain("href=\"/gamarr/Content/Images/Icons/favicon-32x32.png\"");
            output.Should().Contain("href=\"/gamarr/Content/styles.css\" rel=stylesheet");
            output.Should().Contain("src=\"/gamarr/vendor-abc123.js\"");
            output.Should().Contain("src=\"/gamarr/index-abc123.js\"");
            output.Should().NotContain("=/");
        }

        [Test]
        public void should_prefix_unquoted_asset_url_at_end_of_tag()
        {
            var output = Render("<link rel=stylesheet href=/Content/Fonts/fonts.css><title>Gamarr</title>");

            output.Should().Contain("href=\"/gamarr/Content/Fonts/fonts.css\"><title>");
        }

        [TestCase(" data-no-hash")]
        [TestCase("\n      data-no-hash")]
        public void should_not_add_cache_breaker_when_marked_no_hash(string marker)
        {
            var output = Render($"<link href=\"{HashedPath}\"{marker}\n    />");

            output.Should().Contain("href=\"/gamarr/hashed.ico\"");
        }

        [Test]
        public void should_add_cache_breaker_when_not_marked()
        {
            var output = Render($"<link href=\"{HashedPath}\" />");

            output.Should().Contain("href=\"/gamarr/hashed.ico?h=abc\"");
        }

        [Test]
        public void should_not_touch_unquoted_urls_that_are_not_assets()
        {
            var output = Render("<a href=/system/status>Status</a>");

            output.Should().Be("<a href=/system/status>Status</a>");
        }

        [Test]
        public void should_replace_url_base_placeholder()
        {
            var output = Render("<script>window.Gamarr={urlBase:\"__URL_BASE__\"};</script>");

            output.Should().Contain("urlBase:\"/gamarr\"");
        }
    }
}
