using System;
using System.Text.RegularExpressions;

namespace NzbDrone.Core.Update
{
    /// <summary>
    /// Turns a GitHub release body into the <see cref="UpdateChanges"/> the UI
    /// lists. The release workflow writes the body as markdown:
    ///
    ///   ## What's Changed
    ///   * Fixed: Something that was broken (1a2b3c4d) by @author
    ///   * Something new (5e6f7a8b) by @author
    ///
    ///   **Full Changelog**: https://github.com/.../compare/v1...v2
    ///
    /// Radarr/Sonarr's update server hands the UI one short sentence per change,
    /// split into new and fixed, so that is the shape produced here: one change
    /// per bullet, headings, rules, blank lines and the changelog link dropped,
    /// the "Fixed:"/"Fix:" prefix decides the list (and is stripped), and the
    /// "(sha) by @author" tail is removed because it says nothing to a user.
    /// </summary>
    public static class ReleaseNotesParser
    {
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

        private static readonly Regex RuleRegex = new Regex(@"^([-*_])(\s*\1){2,}$", RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex BulletRegex = new Regex(@"^[-*+]\s+", RegexOptions.Compiled, RegexTimeout);
        private static readonly Regex FullChangelogRegex = new Regex(@"^\W*Full\s+Changelog\b", RegexOptions.Compiled | RegexOptions.IgnoreCase, RegexTimeout);

        // " by @user" as written by our workflow, optionally followed by
        // " in <pull request url>" as written by GitHub's generated notes.
        private static readonly Regex AttributionRegex = new Regex(@"\s+by\s+@\S+(\s+in\s+\S+)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase, RegexTimeout);
        private static readonly Regex ShortShaRegex = new Regex(@"\s*\([0-9a-f]{7,40}\)$", RegexOptions.Compiled | RegexOptions.IgnoreCase, RegexTimeout);
        private static readonly Regex FixedPrefixRegex = new Regex(@"^Fix(ed)?\s*:\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase, RegexTimeout);
        private static readonly Regex NewPrefixRegex = new Regex(@"^New\s*:\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase, RegexTimeout);

        public static UpdateChanges Parse(string body)
        {
            var changes = new UpdateChanges();

            if (string.IsNullOrWhiteSpace(body))
            {
                return changes;
            }

            foreach (var rawLine in body.Split('\n'))
            {
                var line = rawLine.Trim();

                if (line.Length == 0 ||
                    line.StartsWith('#') ||
                    RuleRegex.IsMatch(line) ||
                    FullChangelogRegex.IsMatch(line))
                {
                    continue;
                }

                line = BulletRegex.Replace(line, string.Empty);
                line = AttributionRegex.Replace(line, string.Empty);
                line = ShortShaRegex.Replace(line, string.Empty).Trim();

                if (FixedPrefixRegex.IsMatch(line))
                {
                    line = FixedPrefixRegex.Replace(line, string.Empty).Trim();

                    if (line.Length > 0)
                    {
                        changes.Fixed.Add(line);
                    }

                    continue;
                }

                line = NewPrefixRegex.Replace(line, string.Empty).Trim();

                if (line.Length > 0)
                {
                    changes.New.Add(line);
                }
            }

            return changes;
        }
    }
}
