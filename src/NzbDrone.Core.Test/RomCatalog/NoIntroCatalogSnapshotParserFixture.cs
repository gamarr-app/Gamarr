using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.RomCatalog;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.RomCatalog
{
    [TestFixture]
    public class NoIntroCatalogSnapshotParserFixture : CoreTest<NoIntroCatalogSnapshotParser>
    {
        [TestCase("", false)]
        [TestCase(" flags verified", false)]
        [TestCase(" flags baddump", true)]
        [TestCase(" status baddump", true)]
        public void should_read_the_bad_dump_flag_of_a_clrmamepro_rom(string flag, bool isBadDump)
        {
            var content = "clrmamepro (\n\tname \"Nintendo - Game Boy\"\n)\ngame (\n\tname \"Title (USA)\"\n\trom ( name \"Title (USA).gb\" size 4 crc 0A0B0C0D" + flag + " )\n)\n";

            var snapshot = Subject.Parse(content);

            snapshot.Entries.Should().ContainSingle()
                .Which.Hashes.Single().IsBadDump.Should().Be(isBadDump);
        }
    }
}
