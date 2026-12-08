using System.Diagnostics;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class IgnoredExtensionMatcherFixture : CoreTest
    {
        [TestCase("r??", ".r00")]
        [TestCase("r??", ".r99")]
        [TestCase("r??", ".R57")]
        [TestCase("r??", ".rar")]
        [TestCase("r[0-9][0-9]", ".r00")]
        [TestCase(".r??", ".r00")]
        [TestCase("[r-z][0-9][0-9]", ".r00")]
        [TestCase("[r-z][0-9][0-9]", ".s17")]
        [TestCase("[r-z][0-9][0-9]", ".z99")]
        [TestCase("[R-Z][0-9][0-9]", ".s17")]
        [TestCase("[0-9][0-9][0-9]", ".001")]
        [TestCase("[0-9][0-9][0-9]", ".999")]
        [TestCase("*", ".anything")]
        [TestCase("p*", ".par2")]
        [TestCase("*2", ".par2")]
        [TestCase("p*2", ".par2")]
        [TestCase("p*r*2", ".par2")]
        [TestCase("p**2", ".par2")]
        [TestCase("par?", ".par2")]
        [TestCase("[!0-9]ar2", ".par2")]
        [TestCase("[^0-9]ar2", ".par2")]
        [TestCase("[a-]ar2", ".-ar2")]
        [TestCase("[abc]at", ".bat")]
        [TestCase("[-a]at", ".-at")]
        public void should_match_a_wildcard_entry(string entry, string extension)
        {
            IgnoredExtensionMatcher.Parse(entry).IsMatch(extension).Should().BeTrue();
        }

        [TestCase("r??", ".r0")]
        [TestCase("r??", ".r000")]
        [TestCase("r??", ".z00")]
        [TestCase("r[0-9][0-9]", ".rar")]
        [TestCase("r[0-9][0-9]", ".r0a")]
        [TestCase("[r-z][0-9][0-9]", ".a00")]
        [TestCase("[r-z][0-9][0-9]", ".r0a")]
        [TestCase("[r-z][0-9][0-9]", ".zip")]
        [TestCase("[0-9][0-9][0-9]", ".01")]
        [TestCase("[0-9][0-9][0-9]", ".0001")]
        [TestCase("[0-9][0-9][0-9]", ".00a")]
        [TestCase("p*", ".zip")]
        [TestCase("*2", ".par")]
        [TestCase("p*r*2", ".pa2")]
        [TestCase("[!0-9]ar2", ".1ar2")]
        [TestCase("[abc]at", ".dat")]
        [TestCase("?", ".nfo")]
        public void should_not_match_other_extensions(string entry, string extension)
        {
            IgnoredExtensionMatcher.Parse(entry).IsMatch(extension).Should().BeFalse();
        }

        [Test]
        public void should_keep_matching_literals_exactly_as_before()
        {
            var matcher = IgnoredExtensionMatcher.Parse("  .NFO ;  Rar\n.sfv,,");

            matcher.IsMatch(".nfo").Should().BeTrue();
            matcher.IsMatch(".NFO").Should().BeTrue();
            matcher.IsMatch("nfo").Should().BeTrue();
            matcher.IsMatch(".rar").Should().BeTrue();
            matcher.IsMatch(".sfv").Should().BeTrue();
            matcher.IsMatch(".nfos").Should().BeFalse();
            matcher.IsMatch(".nf").Should().BeFalse();
            matcher.Errors.Should().BeEmpty();
            matcher.Literals.Should().BeEquivalentTo(new[] { ".nfo", ".rar", ".sfv" });
        }

        [Test]
        public void should_mix_literals_and_patterns()
        {
            var matcher = IgnoredExtensionMatcher.Parse(".nfo, r??, [0-9][0-9][0-9], .sfv");

            matcher.IsMatch(".nfo").Should().BeTrue();
            matcher.IsMatch(".sfv").Should().BeTrue();
            matcher.IsMatch(".r14").Should().BeTrue();
            matcher.IsMatch(".014").Should().BeTrue();
            matcher.IsMatch(".iso").Should().BeFalse();
            matcher.Literals.Should().BeEquivalentTo(new[] { ".nfo", ".sfv" });
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        [TestCase(" , ,; ")]
        [TestCase(".")]
        public void should_match_nothing_for_a_blank_setting(string setting)
        {
            var matcher = IgnoredExtensionMatcher.Parse(setting);

            matcher.IsMatch(".nfo").Should().BeFalse();
            matcher.Literals.Should().BeEmpty();
            matcher.Errors.Should().BeEmpty();
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(".")]
        public void should_not_match_an_empty_extension(string extension)
        {
            IgnoredExtensionMatcher.Parse("*, ?").IsMatch(extension).Should().BeFalse();
        }

        [TestCase("[r-z", "never closed")]
        [TestCase("r[", "never closed")]
        [TestCase("[]", "lists no characters")]
        [TestCase("[!]", "lists no characters")]
        [TestCase("[z-a]", "runs backwards")]
        public void should_report_a_malformed_pattern_and_never_match_it(string entry, string reason)
        {
            var matcher = IgnoredExtensionMatcher.Parse(entry);

            matcher.Errors.Should().ContainSingle();
            matcher.Errors[0].Should().Contain(entry);
            matcher.Errors[0].Should().Contain(reason);
            matcher.IsMatch(".r00").Should().BeFalse();
            matcher.IsMatch(entry).Should().BeFalse();
        }

        [Test]
        public void should_keep_the_good_entries_next_to_a_bad_one()
        {
            var matcher = IgnoredExtensionMatcher.Parse("nfo, [r-z, r??");

            matcher.Errors.Should().ContainSingle();
            matcher.IsMatch(".nfo").Should().BeTrue();
            matcher.IsMatch(".r01").Should().BeTrue();
        }

        [Test]
        public void should_refuse_an_entry_that_is_too_long()
        {
            var matcher = IgnoredExtensionMatcher.Parse(new string('a', IgnoredExtensionMatcher.MaxEntryLength + 1) + "*");

            matcher.Errors.Should().ContainSingle();
            matcher.Errors[0].Should().Contain("longer than");
        }

        [Test]
        public void should_not_backtrack_catastrophically()
        {
            // The pattern a regex engine takes exponential time on. The matcher
            // is a two-pointer walk, so it is quadratic at worst.
            var matcher = IgnoredExtensionMatcher.Parse("*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b");
            var input = new string('a', 2000);
            var timer = Stopwatch.StartNew();

            matcher.IsMatch("." + input).Should().BeFalse();

            timer.Elapsed.TotalSeconds.Should().BeLessThan(5);
        }
    }
}
