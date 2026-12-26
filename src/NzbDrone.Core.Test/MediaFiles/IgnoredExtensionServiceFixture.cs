using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class IgnoredExtensionServiceFixture : CoreTest<IgnoredExtensionService>
    {
        private void GivenSetting(string value)
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.UserIgnoredExtensions)
                  .Returns(value);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase(" , ,; ")]
        [TestCase(".")]
        public void should_parse_blank_setting_to_nothing(string setting)
        {
            IgnoredExtensionMatcher.Parse(setting).Literals.Should().BeEmpty();
        }

        [TestCase(".zip,.rar", ".zip", ".rar")]
        [TestCase("zip, rar", ".zip", ".rar")]
        [TestCase("  .ZIP ;  Rar\n.nfo ", ".zip", ".rar", ".nfo")]
        [TestCase("..nfo,,nfo", ".nfo")]
        [TestCase("nfo, r??, [0-9][0-9][0-9]", ".nfo")]
        public void should_normalise_the_setting(string setting, params string[] expected)
        {
            IgnoredExtensionMatcher.Parse(setting).Literals.Should().BeEquivalentTo(expected);
        }

        [TestCase("Game/readme.nfo")]
        [TestCase("Game/README.NFO")]
        [TestCase("Game.v1.0/Game.zip")]
        public void should_ignore_listed_extensions_regardless_of_case_or_dots(string path)
        {
            GivenSetting("nfo, .ZIP");

            Subject.IsIgnored(path).Should().BeTrue();
        }

        [TestCase("Game/game.iso")]
        [TestCase("Game/nfo")]
        [TestCase("Game/readme.nfo.iso")]
        [TestCase("Game/noextension")]
        [TestCase("")]
        [TestCase(null)]
        public void should_not_ignore_other_paths(string path)
        {
            GivenSetting("nfo, .zip");

            Subject.IsIgnored(path).Should().BeFalse();
        }

        [TestCase("Game/Game.r00")]
        [TestCase("Game/Game.R14")]
        [TestCase("Game/Game.s99")]
        [TestCase("Game/Game.z01")]
        [TestCase("Game/Game.7z.001")]
        [TestCase("Game/Game.7z.999")]
        [TestCase("Game/Game.nfo")]
        public void should_ignore_what_a_wildcard_entry_matches(string path)
        {
            GivenSetting("nfo, [r-z][0-9][0-9], [0-9][0-9][0-9]");

            Subject.IsIgnored(path).Should().BeTrue();
        }

        [TestCase("Game/Game.rar")]
        [TestCase("Game/Game.zip")]
        [TestCase("Game/Game.7z")]
        [TestCase("Game/Game.part01.rar")]
        [TestCase("Game/Game.r0")]
        [TestCase("Game/Game.a00")]
        [TestCase("Game/Game.0001")]
        public void should_not_ignore_what_a_wildcard_entry_does_not_match(string path)
        {
            GivenSetting("nfo, [r-z][0-9][0-9], [0-9][0-9][0-9]");

            Subject.IsIgnored(path).Should().BeFalse();
        }

        [Test]
        public void should_follow_a_change_of_the_setting()
        {
            GivenSetting("nfo");

            Subject.IsIgnored("Game/Game.r00").Should().BeFalse();

            GivenSetting("nfo, r??");

            Subject.IsIgnored("Game/Game.r00").Should().BeTrue();
        }

        [Test]
        public void should_ignore_nothing_by_default()
        {
            GivenSetting(string.Empty);

            Subject.IsIgnored("Game/game.zip").Should().BeFalse();
        }
    }
}
