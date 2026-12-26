using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.RomCatalog
{
    /// <summary>
    /// What the loaded catalogs can say about the files of a platform. A file
    /// outside that is not checked, rather than being called unknown.
    /// </summary>
    public class NoIntroCatalogCoverage
    {
        // Disc consoles whose catalogs only list downloads. No-Intro does not
        // catalog their discs, although a few downloads are disc images too.
        private static readonly PlatformFamily[] DownloadOnlyPlatforms =
        {
            PlatformFamily.SonyPS3,
            PlatformFamily.NintendoWii,
            PlatformFamily.NintendoWiiU
        };

        private readonly Dictionary<int, NoIntroCatalogEntry> _entries;
        private readonly NoIntroHashIndex _hashes;
        private readonly Dictionary<PlatformFamily, HashSet<string>> _extensions;
        private readonly Dictionary<PlatformFamily, HashSet<string>> _names;

        public NoIntroCatalogCoverage(IEnumerable<NoIntroCatalogEntry> entries, IEnumerable<NoIntroCatalogHash> hashes)
        {
            var hashList = hashes.ToList();
            var hashedEntryIds = hashList.Select(x => x.CatalogEntryId).ToHashSet();

            // An entry without a hash has nothing to be matched against (a
            // catalog sync writes entries first), so it covers nothing.
            _entries = entries
                .Where(x => x.PlatformFamily != PlatformFamily.Unknown && hashedEntryIds.Contains(x.Id))
                .ToDictionary(x => x.Id);
            _hashes = new NoIntroHashIndex(hashList.Where(x => _entries.ContainsKey(x.CatalogEntryId)));

            var byPlatform = _entries.Values.GroupBy(x => x.PlatformFamily).ToList();

            _extensions = byPlatform.ToDictionary(
                x => x.Key,
                x => x.Select(e => Path.GetExtension(e.CanonicalFileName)).ToHashSet(StringComparer.OrdinalIgnoreCase));

            _names = byPlatform.ToDictionary(
                x => x.Key,
                x => x.SelectMany(e => new[] { e.CanonicalFileName, e.NumberedCanonicalFileName })
                      .Where(name => name != null)
                      .Select(name => Path.GetFileNameWithoutExtension(name))
                      .ToHashSet(StringComparer.OrdinalIgnoreCase));
        }

        public bool Covers(PlatformFamily platform)
        {
            return _extensions.ContainsKey(platform);
        }

        /// <summary>
        /// Why a file of this name cannot be compared on a covered platform, or
        /// None when it can.
        /// </summary>
        public NoIntroVerificationReason WhyNotComparable(PlatformFamily platform, string fileName)
        {
            var extension = Path.GetExtension(fileName);

            if (DownloadOnlyPlatforms.Contains(platform) && MediaFileExtensions.DiskExtensions.Contains(extension))
            {
                return NoIntroVerificationReason.DiscImage;
            }

            // .smc is the other common name for a .sfc Super Nintendo dump.
            if (extension.Equals(".smc", StringComparison.OrdinalIgnoreCase))
            {
                extension = ".sfc";
            }

            return _extensions[platform].Contains(extension)
                ? NoIntroVerificationReason.None
                : NoIntroVerificationReason.UnsupportedFileType;
        }

        /// <summary>Whether an entry of this platform goes by the file's name.</summary>
        public bool HasEntryNamed(PlatformFamily platform, string fileName)
        {
            return _names[platform].Contains(Path.GetFileNameWithoutExtension(fileName));
        }

        public List<NoIntroCatalogHash> FindMatches(GameFileHash dump)
        {
            return _hashes.Find(dump);
        }

        public NoIntroCatalogEntry GetEntry(int entryId)
        {
            return _entries[entryId];
        }
    }
}
