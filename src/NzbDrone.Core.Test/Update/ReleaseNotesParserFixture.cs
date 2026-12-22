using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Update;

namespace NzbDrone.Core.Test.Update
{
    [TestFixture]
    public class ReleaseNotesParserFixture : CoreTest
    {
        // Release bodies exactly as GitHub returns them for gamarr-app/Gamarr
        // (v1.1.0.768 is a nightly, v1.0.9 the stable that followed v1.0.8).
        private const string NightlyBody = """
## What's Changed
* Fixed: A PC scene release grabbed for a console entry (Unrailed-RUNE into a Switch entry) is rejected at grab and at import (61a20aba) by @Claude

**Full Changelog**: https://github.com/gamarr-app/Gamarr/compare/v1.1.0.767...v1.1.0.768
""";

        private const string StableBody = """
## What's Changed
* Fix the build of the grab title tests (bc78e4d9) by @Claude
* Fix: Take an imported game's release group from the title it was grabbed as (#298) (fd6c05c2) by @Claude
* Fix: A game file is scored on the title it was grabbed as (#298) (1d59eb31) by @Claude
* Give the queue controller tests a custom format list (cc8394fb) by @Claude
* Match newer rTorrent's wording for a missing torrent (9ebb9eeb) by @Claude
* Fixed: Removing a queue item already gone from Deluge/rTorrent failed with a 500 (50f42e9e) by @Claude
* Fixed: Settings lost from config.xml when two threads write it at once (907ac660) by @Claude
* Fix: Keep DLC and updates when replacing a game stored as a folder (7c4c3562) by @Claude
* Fixed: Deleting imported files when marking a download failed (c8540b64) by @Claude
* Fix: Never re-grab the release that was just imported (#298) (8bf40a31) by @Claude
* ci: move label-actions to v5, which accepts GitHub's longer tokens (55ece466) by @Claude
* Bump .NET runtime and Microsoft packages to 10.0.16 (381f6ee4) by @Claude
* Fix: Say why when an import can't be read from disk (26e78e51) by @Claude
* Fix incomplete param docs that broke the build (5f13ffa3) by @Claude
* Extract RAR sets that record no unpacked size, and say why when refused (857df2c0) by @Claude
* Stop parallel test fixtures editing the live NLog configuration (ce0d3b05) by @Claude
* Fix the Sentry middleware test's mock and a comment's placement (f765a13a) by @Claude
* Make reporting a bug easy: slim issue forms and an in-app Report a problem link (48e6793e) by @Claude
* Retry the log cleansing timing test on a stalled runner (113b3c3c) by @Claude
* Read a stored RAR file that records no size straight from its volumes (ef6d81ef) by @Claude
* Refuse a RAR set that records no entry size instead of calling it damaged (1321d74c) by @Claude
* Retry the Docker image's downloads and fail on an HTTP error (9fb6a5d0) by @Claude
* Fix the RAWG-only add test store and a discover row type (#296) (928d5190) by @Claude
* Make RAWG-only games first-class library entries (#296) (f2a1a342) by @Claude
* Reject unknown provider implementations, mismatched contracts and null fields with a 400 (e909779e) by @Claude
* Roll back the copy when a move cannot delete its source, and keep manual import failures classifiable (be7ad282) by @Claude
* Say why an update could not be installed, and don't report unwritable program folders (a641ca22) by @Claude
* Fix the build and a test after the multi-part archive change (#295) (b988a7a3) by @Claude
* Import multi-part archive releases as their contents (#295) (2bdc5fa0) by @Claude
* Read the release name behind a tracker's "(year) [Platform / ...]" and match editions and per-platform years (#294) (7b8e91a8) by @Claude
* Use an explicit array for RetryExceptions to satisfy StyleCop (f7f95ddd) by @Claude
* Record upstream watermark after 2026-12-07 triage (8f63d9aa) by @Claude
* Test Scheduler uses its own timer after a restart (upstream sonarr 343e9ef7) (05652d50) by @Claude
* Optimize search worker performance (upstream radarr b1927a51) (be8dec39) by @Claude
* Fixed: Parse a year inside a game title as part of the title (upstream radarr bcb4522d) (239b2139) by @Claude
* Match the babel preset-env corejs version to core-js (upstream radarr 4881fc7b) (43fea0a9) by @Claude
* Improve retrying only on HttpRequestException (upstream radarr e8411014) (072180e5) by @Claude
* Fixed: Prevent starting an update while the update client is still running (upstream radarr 748f922f) (c051781d) by @Claude
* Fix selecting original for game info language (upstream radarr 33b361f3) (4a74d0c7) by @Claude
* Fixed: Duplicate tray icons after restarting on Windows (upstream sonarr 791f4edf) (e0b8b3cb) by @Claude
* Initialize Sentry only once per process (upstream sonarr 67e31758) (048ae34d) by @Claude
* Register global exception handlers only once (upstream sonarr 6e08d614) (85b987a7) by @Claude
* Fixed: Scheduled tasks stopping after in-app restarts (upstream sonarr bbee4c4c) (d608f81b) by @Claude
* Test CommandExecutor keeps running after a restart (upstream sonarr dbb0c0d3) (c72ae287) by @Claude
* Use a per-instance cancellation token in CommandExecutor (upstream sonarr d638ba08) (54b988ae) by @Claude
* Retry failing real HttpClient test (upstream radarr 66189b5e) (494edd88) by @Claude
* Fixed: Keep multiple Set-Cookie response headers separate (upstream radarr baf55ead) (f77e0453) by @Claude
* Bump @babel/core from 7.29.13 to 7.29.17 (#291) (f2e27b67) by @dependabot[bot]
* Bump @babel/preset-env from 7.29.7 to 7.29.17 (#292) (1b6881a4) by @dependabot[bot]
* Bump the npm-minor-patch group with 19 updates (#290) (1a123749) by @dependabot[bot]
* Bump the nuget-minor-patch group with 3 updates (#289) (cab59f9a) by @dependabot[bot]
* Collapse separators without substring copies (8cfc3b7e) by @Claude
* Collapse repeated separators in game paths without converting slashes (d7d60ff9) by @Claude
* Test file existence against the canonical path and canonicalise stored paths (0b76df78) by @Claude
* Force the fixed glob version for every build dependency (64c16be2) by @Claude
* Explain a wrongly started updater instead of reporting a crash (79157b2e) by @Claude

**Full Changelog**: https://github.com/gamarr-app/Gamarr/compare/v1.0.8...v1.0.9
""";

        [Test]
        public void should_split_nightly_body_into_one_change_per_bullet()
        {
            var changes = ReleaseNotesParser.Parse(NightlyBody);

            changes.New.Should().BeEmpty();
            changes.Fixed.Should().Equal("A PC scene release grabbed for a console entry (Unrailed-RUNE into a Switch entry) is rejected at grab and at import");
        }

        [Test]
        public void should_split_stable_body_into_new_and_fixed()
        {
            var changes = ReleaseNotesParser.Parse(StableBody);

            changes.Fixed.Should().HaveCount(13);
            changes.New.Should().HaveCount(43);

            changes.Fixed.Should().StartWith("Take an imported game's release group from the title it was grabbed as (#298)");
            changes.Fixed.Should().Contain("Removing a queue item already gone from Deluge/rTorrent failed with a 500");
            changes.Fixed.Should().Contain("Deleting imported files when marking a download failed");

            // "Fix the ..." without a colon is a commit subject, not a Fixed: entry.
            changes.New.Should().StartWith("Fix the build of the grab title tests");
            changes.New.Should().Contain("Bump the npm-minor-patch group with 19 updates (#290)");
        }

        [Test]
        public void should_not_keep_markup_or_attribution_in_any_change()
        {
            var changes = ReleaseNotesParser.Parse(StableBody);
            var all = changes.New.Concat(changes.Fixed).ToList();

            all.Should().HaveCount(56);
            all.Should().NotContain(c => c.Contains('\n'));
            all.Should().NotContain(c => c.StartsWith('*') || c.StartsWith('#'));
            all.Should().NotContain(c => c.Contains("by @"));
            all.Should().NotContain(c => c.Contains("Full Changelog"));
            all.Should().NotContain(c => c.StartsWith("Fixed:") || c.StartsWith("Fix:"));
            all.Should().NotContain(c => Regex.IsMatch(c, @"\([0-9a-f]{8}\)$"));
        }

        [Test]
        public void should_return_empty_changes_for_a_blank_body([Values(null, "", "   ", "\n\n")] string body)
        {
            var changes = ReleaseNotesParser.Parse(body);

            changes.New.Should().BeEmpty();
            changes.Fixed.Should().BeEmpty();
        }

        [Test]
        public void should_return_empty_changes_when_only_headings_and_links_are_present()
        {
            var changes = ReleaseNotesParser.Parse("## What's Changed\n\n---\n\n**Full Changelog**: https://github.com/gamarr-app/Gamarr/compare/v1.0.7...v1.0.8\n");

            changes.New.Should().BeEmpty();
            changes.Fixed.Should().BeEmpty();
        }

        [Test]
        public void should_handle_windows_line_endings()
        {
            var changes = ReleaseNotesParser.Parse("## What's Changed\r\n* Fixed: One (11111111) by @Claude\r\n* Two (22222222) by @Claude\r\n\r\n**Full Changelog**: https://example.com\r\n");

            changes.Fixed.Should().Equal("One");
            changes.New.Should().Equal("Two");
        }

        [TestCase("* Fix: Lower case prefix (abcdef12) by @Claude", "Fixed", "Lower case prefix")]
        [TestCase("- FIXED : Spaced prefix by @Claude", "Fixed", "Spaced prefix")]
        [TestCase("* New: Platform column (4627a402) by @Claude", "New", "Platform column")]
        [TestCase("* Bump Npgsql from 10.0.4 to 11.0.0 (53dc8abe) by @dependabot[bot]", "New", "Bump Npgsql from 10.0.4 to 11.0.0")]
        [TestCase("* Fixed: Generated notes style by @someone in https://github.com/gamarr-app/Gamarr/pull/310", "Fixed", "Generated notes style")]
        [TestCase("+ Plain subject without attribution", "New", "Plain subject without attribution")]
        [TestCase("Release notes", "New", "Release notes")]
        public void should_clean_a_single_entry(string line, string list, string expected)
        {
            var changes = ReleaseNotesParser.Parse(line);

            (list == "Fixed" ? changes.Fixed : changes.New).Should().Equal(expected);
            (list == "Fixed" ? changes.New : changes.Fixed).Should().BeEmpty();
        }

        [Test]
        public void should_not_treat_an_issue_reference_as_a_short_sha()
        {
            var changes = ReleaseNotesParser.Parse("* Fix: Never re-grab the release that was just imported (#298) (8bf40a31) by @Claude");

            changes.Fixed.Should().Equal("Never re-grab the release that was just imported (#298)");
        }

        [Test]
        public void should_drop_an_entry_that_is_only_a_prefix()
        {
            var changes = ReleaseNotesParser.Parse("* Fixed:\n* New: (abcdef12) by @Claude");

            changes.New.Should().BeEmpty();
            changes.Fixed.Should().BeEmpty();
        }
    }
}
