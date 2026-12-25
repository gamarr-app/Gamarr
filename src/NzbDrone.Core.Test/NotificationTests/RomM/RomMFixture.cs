using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Games;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.RomM;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.NotificationTests.RomM
{
    [TestFixture]
    public class RomMFixture : CoreTest<Notifications.RomM.RomM>
    {
        private RomMSettings _settings;

        [SetUp]
        public void SetUp()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());

            _settings = new RomMSettings
            {
                Host = "localhost",
                AccessToken = "rmm_token"
            };

            Subject.Definition = new NotificationDefinition
            {
                Settings = _settings
            };

            GivenScanAccepted(true);
        }

        private void GivenScanAccepted(bool accepted)
        {
            Mocker.GetMock<IRomMProxy>()
                  .Setup(s => s.StartQuickScan(_settings))
                  .Returns(accepted);
        }

        private void GivenImport(int gameId)
        {
            Subject.OnDownload(new DownloadMessage { Game = new Game { Id = gameId } });
        }

        private void VerifyScans(int count)
        {
            Mocker.GetMock<IRomMProxy>()
                  .Verify(s => s.StartQuickScan(_settings), Times.Exactly(count));
        }

        [Test]
        public void should_scan_once_for_a_batch_of_events()
        {
            GivenImport(1);
            GivenImport(2);
            Subject.OnGameRename(new Game { Id = 3 }, null);
            Subject.OnGameFileDelete(new GameFileDeleteMessage { Game = new Game { Id = 4 } });
            Subject.OnGameDelete(new GameDeleteMessage(new Game { Id = 5 }, true));

            Subject.ProcessQueue();
            Subject.ProcessQueue();

            VerifyScans(1);
        }

        [Test]
        public void should_ask_again_until_the_running_scan_is_done()
        {
            GivenScanAccepted(false);
            GivenImport(1);

            Subject.ProcessQueue();
            VerifyScans(1);

            GivenScanAccepted(true);
            Subject.ProcessQueue();
            Subject.ProcessQueue();

            VerifyScans(2);
        }

        [Test]
        public void should_not_scan_when_game_is_deleted_without_files()
        {
            Subject.OnGameDelete(new GameDeleteMessage(new Game { Id = 1 }, false));

            Subject.ProcessQueue();

            VerifyScans(0);
        }

        [Test]
        public void should_not_scan_when_update_library_is_disabled()
        {
            _settings.UpdateLibrary = false;
            GivenImport(1);

            Subject.ProcessQueue();

            VerifyScans(0);
        }
    }
}
