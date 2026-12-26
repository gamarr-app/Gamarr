using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Games;
using NzbDrone.Core.MetadataSource.RAWG;
using NzbDrone.Core.MetadataSource.RAWG.Resource;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.RAWG
{
    [TestFixture]
    public class RawgProxyMapGameFixture : CoreTest<RawgProxy>
    {
        [Test]
        public void should_not_ask_rawg_for_an_igdb_id()
        {
            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.RawgApiKey)
                  .Returns("key");

            var game = new GameMetadata { Title = "The Witcher 3", IgdbId = 1942 };

            Subject.MapGameToIgdbGame(game).Should().BeSameAs(game);

            Mocker.GetMock<IHttpClient>()
                  .Verify(c => c.Get<RawgGameResource>(It.IsAny<HttpRequest>()), Times.Never());
        }
    }
}
