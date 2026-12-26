using System;
using System.Collections.Generic;
using Gamarr.Api.V3.Games;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaCover;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test.v3.Games
{
    [TestFixture]
    public class GameControllerDlcFixture : TestBase<GameController>
    {
        [Test]
        public void should_give_the_dlc_of_a_game_local_cover_urls()
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetGame(1))
                  .Returns(new Game { Id = 1, Title = "Hades", IgdbId = 1000 });

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetDlcsForGame(1000))
                  .Returns(new List<Game> { new Game { Id = 2, Title = "The Blood Price" } });

            Subject.GetDlcsForGame(1);

            Mocker.GetMock<IMapCoversToLocal>()
                  .Verify(m => m.ConvertToLocalUrls(2, It.IsAny<IEnumerable<NzbDrone.Core.MediaCover.MediaCover>>(), It.IsAny<DateTime?>()), Times.Once());
        }
    }
}
