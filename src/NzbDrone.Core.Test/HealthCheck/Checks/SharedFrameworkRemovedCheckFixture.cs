using Moq;
using NUnit.Framework;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.HealthCheck.Checks;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class SharedFrameworkRemovedCheckFixture : CoreTest<SharedFrameworkRemovedCheck>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ILocalizationService>()
                  .Setup(s => s.GetLocalizedString(It.IsAny<string>()))
                  .Returns("Some Error Message");
        }

        [Test]
        public void should_return_error_when_the_framework_folder_is_gone()
        {
            Mocker.GetMock<ISharedFramework>()
                  .Setup(s => s.IsRemoved())
                  .Returns(true);

            Subject.Check().ShouldBeError();
        }

        [Test]
        public void should_return_ok_when_the_framework_folder_is_there()
        {
            Mocker.GetMock<ISharedFramework>()
                  .Setup(s => s.IsRemoved())
                  .Returns(false);

            Subject.Check().ShouldBeOk();
        }

        [Test]
        public void should_run_on_schedule()
        {
            Assert.That(Subject.CheckOnSchedule, Is.True);
        }
    }
}
