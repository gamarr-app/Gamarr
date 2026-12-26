using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.RomCatalog;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.RomCatalog
{
    [TestFixture]
    public class NoIntroRenameProfileEvaluatorFixture : CoreTest
    {
        private readonly NoIntroCatalogEntry _entry = new () { CanonicalFileName = "F-Zero (Japan).gba" };

        [TestCase(RenameProfile.NoIntroCanonical, "F-Zero (Japan).gba", true)]
        [TestCase(RenameProfile.NoIntroCanonical, "F-Zero (Japan).zip", true)]
        [TestCase(RenameProfile.NoIntroCanonical, "F-Zero.gba", false)]
        [TestCase(RenameProfile.Gamarr, "F-Zero.gba", true)]
        [TestCase(RenameProfile.SwitchOwnfoil, "F-Zero.gba", true)]
        [TestCase(RenameProfile.NoIntroCanonical, "0001 - F-Zero (Japan).zip", false)]
        [TestCase(RenameProfile.NoIntroPreserveById, "0001 - F-Zero (Japan).zip", true)]
        [TestCase(RenameProfile.NoIntroPreserveById, "0001 - F-Zero (Japan).gba", true)]
        public void should_compare_a_rom_or_its_zip_with_the_catalog_name(RenameProfile profile, string fileName, bool matches)
        {
            NoIntroRenameProfileEvaluator.MatchesProfile(_entry, fileName, profile).Should().Be(matches);
        }

        [TestCase(RenameProfile.Gamarr, "wrong.gba", "F-Zero (Japan).gba")]
        [TestCase(RenameProfile.Gamarr, "wrong.zip", "F-Zero (Japan).zip")]
        [TestCase(RenameProfile.NoIntroPreserveById, "0001 - F-Zero (Japan).zip", "0001 - F-Zero (Japan).zip")]
        public void should_expect_the_extension_of_the_container(RenameProfile profile, string fileName, string expected)
        {
            NoIntroRenameProfileEvaluator.GetExpectedFileName(_entry, fileName, profile).Should().Be(expected);
        }
    }
}
