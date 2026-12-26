using System.Collections.Generic;
using System.Linq;

namespace NzbDrone.Core.RomCatalog
{
    /// <summary>
    /// The one rule for which catalog hashes a dump matches: by SHA1, else by
    /// MD5, else by CRC32.
    /// </summary>
    public class NoIntroHashIndex
    {
        private readonly ILookup<string, NoIntroCatalogHash> _hashes;

        public NoIntroHashIndex(IEnumerable<NoIntroCatalogHash> hashes)
        {
            _hashes = hashes.ToLookup(x => Key(x.HashType, x.HashValue));
        }

        public List<NoIntroCatalogHash> Find(GameFileHash dump)
        {
            foreach (var (type, value) in new[] { ("sha1", dump.Sha1), ("md5", dump.Md5), ("crc32", dump.Crc32) })
            {
                var matches = _hashes[Key(type, value)].ToList();

                if (!string.IsNullOrWhiteSpace(value) && matches.Count > 0)
                {
                    return matches;
                }
            }

            return new List<NoIntroCatalogHash>();
        }

        private static string Key(string hashType, string hashValue)
        {
            return $"{hashType}:{hashValue}".ToLowerInvariant();
        }
    }
}
