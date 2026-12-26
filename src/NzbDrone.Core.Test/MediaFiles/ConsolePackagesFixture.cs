using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class ConsolePackagesFixture : CoreTest
    {
        [TestCase("DLC/content.pkg", ReleaseContentType.DlcOnly)]
        [TestCase("Game Title/DLC/Costumes/content.pkg", ReleaseContentType.DlcOnly)]
        [TestCase("Update/content.pkg", ReleaseContentType.UpdateOnly)]
        [TestCase("Updates/v1.05/content.pkg", ReleaseContentType.UpdateOnly)]
        [TestCase("Update 1.05/content.pkg", ReleaseContentType.UpdateOnly)]
        [TestCase(@"Game Title\Patch\content.pkg", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Title.Update.v1.05.pkg", ReleaseContentType.UpdateOnly)]
        public void should_tell_an_add_on_package_by_its_folder_or_name(string path, ReleaseContentType expected)
        {
            ConsolePackages.GetRole(path, Array.Empty<string>()).Should().Be(expected);
        }

        [TestCase("baseGame.pkg")]
        [TestCase("Patch.Quest.v1.0-GRP/content.pkg")]
        public void should_not_guess_what_a_package_is_without_a_sign(string path)
        {
            ConsolePackages.GetRole(path, Array.Empty<string>()).Should().BeNull();
        }

        [Test]
        public void should_take_the_package_beside_the_dlc_folder_for_the_base_game()
        {
            ConsolePackages.GetRole("Updates/baseGame.pkg", new[] { "DLC", "Backports" })
                           .Should().Be(ReleaseContentType.BaseGame);
        }

        [TestCase("base.pkg", "DLC/a.pkg")]
        [TestCase("base.pkg", "Backports/4.03.zip")]
        [TestCase("base.pkg", "Update/a.pkg")]
        [TestCase("base.pkg", "DLC/a.rar")]
        public void should_split_a_package_release_with_add_ons_or_backports(string first, string second)
        {
            ConsolePackages.NeedsSplit(new[] { first, second }).Should().BeTrue();
        }

        // Nothing tells these apart, or they are files of one dumped game.
        [TestCase("game_0.pkg", "game_1.pkg")]
        [TestCase("game.pkg", "game.nfo")]
        [TestCase("eboot.bin", "DLC/a.pkg")]
        [TestCase("game.nsp", "DLC/a.nsp")]
        public void should_keep_any_other_release_whole(string first, string second)
        {
            ConsolePackages.NeedsSplit(new[] { first, second }).Should().BeFalse();
        }
    }
}
