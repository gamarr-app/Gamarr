using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class GameFileUnitFixture
    {
        [TestCase("Updates/v1.5/game.exe", "Updates")]
        [TestCase("Updates\\v1.5\\game.exe", "Updates")]
        [TestCase("Updates/v1.5", "Updates")]
        [TestCase("DLC/The Blood Price/dlc.bin", "DLC")]
        public void should_name_the_unit_under_its_folder(string relativePath, string folder)
        {
            var unit = GameFileUnit.GetUnitName(relativePath, folder);

            unit.Should().Be(folder == "Updates" ? "v1.5" : "The Blood Price");
        }

        [TestCase("Updates/v1.5/game.exe", "DLC")]
        [TestCase("DLC/Pack/dlc.bin", "Updates")]
        [TestCase("game.exe", "Updates")]
        [TestCase("Updates", "Updates")]
        [TestCase("", "Updates")]
        [TestCase(null, "DLC")]
        public void should_name_no_unit_for_a_path_outside_the_folder(string relativePath, string folder)
        {
            GameFileUnit.GetUnitName(relativePath, folder).Should().BeEmpty();
        }

        [Test]
        public void should_classify_by_the_same_prefix_the_unit_name_reads()
        {
            var update = new GameFile { RelativePath = "Updates\\v2.0\\patch.exe" };
            var dlc = new GameFile { RelativePath = "DLC/Pack/dlc.bin" };
            var folderRecord = new GameFile { RelativePath = string.Empty };

            GameFileUnit.IsUpdate(update).Should().BeTrue();
            GameFileUnit.IsDlc(dlc).Should().BeTrue();
            GameFileUnit.IsBase(folderRecord).Should().BeTrue();
            GameFileUnit.IsUpdate(folderRecord).Should().BeFalse();
        }

        [TestCase("updates/v1.5/game.nsp", "Updates")]
        [TestCase("Dlc\\Pack\\dlc.nsp", "DLC")]
        public void should_match_the_folder_names_in_any_case(string relativePath, string folder)
        {
            GameFileUnit.GetUnitName(relativePath, folder).Should().NotBeEmpty();
            GameFileUnit.IsBase(new GameFile { RelativePath = relativePath }).Should().BeFalse();
        }
    }
}
