using System;
using System.IO;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// The single place that decides whether a file is excluded from import by
    /// the user's "Ignored File Extensions" media management setting. Every
    /// import path (disk scan, downloaded import, manual import, folder copy,
    /// archive extraction) asks this rather than parsing the setting itself.
    ///
    /// The setting wins over built-in game extensions: listing .zip means a
    /// .zip is never treated as a game payload, is never inspected or extracted,
    /// and is left out of folder copies. Entries may be literal extensions or
    /// simple wildcards such as "[0-9][0-9][0-9]"; see <see cref="IgnoredExtensionMatcher"/>.
    /// </summary>
    public interface IIgnoredExtensionService
    {
        bool IsIgnored(string path);
    }

    public class IgnoredExtensionService : IIgnoredExtensionService
    {
        private readonly IConfigService _configService;

        // The setting is read for every file of every scan, so parse it once
        // per distinct value. Replaced as a whole, never mutated.
        private volatile CachedMatcher _cached;

        public IgnoredExtensionService(IConfigService configService)
        {
            _configService = configService;
        }

        public bool IsIgnored(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var setting = _configService.UserIgnoredExtensions;

            if (string.IsNullOrWhiteSpace(setting))
            {
                return false;
            }

            var extension = Path.GetExtension(path);

            if (string.IsNullOrEmpty(extension))
            {
                return false;
            }

            var cached = _cached;

            if (cached == null || !string.Equals(cached.Setting, setting, StringComparison.Ordinal))
            {
                cached = new CachedMatcher(setting, IgnoredExtensionMatcher.Parse(setting));
                _cached = cached;
            }

            return cached.Matcher.IsMatch(extension);
        }

        private class CachedMatcher
        {
            public CachedMatcher(string setting, IgnoredExtensionMatcher matcher)
            {
                Setting = setting;
                Matcher = matcher;
            }

            public string Setting { get; }
            public IgnoredExtensionMatcher Matcher { get; }
        }
    }
}
