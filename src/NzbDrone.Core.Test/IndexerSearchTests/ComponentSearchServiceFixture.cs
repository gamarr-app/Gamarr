using Moq;
using NUnit.Framework;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class ComponentSearchServiceFixture : CoreTest<ComponentSearchService>
    {
        [Test]
        public void should_skip_a_component_search_whose_component_was_deleted()
        {
            Mocker.GetMock<IGameComponentService>()
                .Setup(s => s.Find(42))
                .Returns((GameComponent)null);

            Assert.DoesNotThrow(() => Subject.Execute(new GameComponentSearchCommand { ComponentId = 42 }));

            Mocker.GetMock<ISearchForReleases>()
                .Verify(s => s.GameComponentSearch(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }
    }
}
