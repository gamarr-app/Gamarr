using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Tags;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Tags
{
    [TestFixture]
    public class TagRepositoryFixture : DbTest<TagRepository, Tag>
    {
        [Test]
        public void should_find_stored_label_whatever_the_case_asked()
        {
            Subject.Insert(new Tag { Label = "retro" });

            var found = Subject.FindByLabel("Retro");

            found.Should().NotBeNull();
            found.Label.Should().Be("retro");
        }

        [Test]
        public void should_return_null_for_unknown_label()
        {
            Subject.Insert(new Tag { Label = "retro" });

            Subject.FindByLabel("modern").Should().BeNull();
        }
    }
}
