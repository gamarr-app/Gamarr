using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// Recognises multi-volume archives from file names alone: which files are
    /// the volumes of one archive, which volume starts it, and which volumes are
    /// missing. The single place that knows the naming schemes, so the import
    /// decision, the disk scan and the archive reader cannot disagree about
    /// what is a fragment.
    ///
    /// Schemes: name.part01.rar (any digit width), name.rar + name.r00 +
    /// name.r01 (name.s00 after name.r99), name.7z.001 / name.zip.001 /
    /// name.rar.001 (raw pieces), and name.z01 + name.zip (the .zip is the last
    /// volume). A bare name.001 is NOT recognised: without an inner extension
    /// there is no telling an archive from a split disc image, and the latter is
    /// an ordinary game file.
    /// </summary>
    public static class ArchiveVolumes
    {
        // Volume numbers beyond this are not volume numbers (a year, a build
        // number), and the cap keeps the gap search bounded for hostile names.
        private const int MaxVolumeNumber = 9999;

        // Sorts after every real volume number: the .zip of a name.z01 set.
        private const int ZipLastNumber = int.MaxValue;

        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

        private static readonly Regex RarPartRegex = new (@"^(?<base>.+)\.part(?<n>\d+)\.rar$", Options);
        private static readonly Regex SplitFileRegex = new (@"^(?<base>.+)\.(?<fmt>7z|zip|rar)\.(?<n>\d{3,})$", Options);
        private static readonly Regex RarOldVolumeRegex = new (@"^(?<base>.+)\.(?<letter>[r-y])(?<n>\d\d)$", Options);
        private static readonly Regex RarOldFirstRegex = new (@"^(?<base>.+)\.rar$", Options);
        private static readonly Regex ZipOldVolumeRegex = new (@"^(?<base>.+)\.z(?<n>\d{2,})$", Options);
        private static readonly Regex ZipOldLastRegex = new (@"^(?<base>.+)\.zip$", Options);

        // The part of the naming schemes that is unambiguous from the name alone.
        private static readonly Regex VolumeFileNameRegex = new (@"(\.part\d+\.rar|\.(?:7z|zip|rar)\.\d{3,}|\.r\d\d|\.z\d{2,})$", Options);

        /// <summary>
        /// True when the file name is, by itself, a volume of a multi-volume
        /// archive: .part03.rar, .7z.002, .r00, .z01. Says nothing about whether
        /// the other volumes exist.
        /// </summary>
        public static bool IsVolumeFileName(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && VolumeFileNameRegex.IsMatch(Path.GetFileName(path));
        }

        /// <summary>
        /// Group the paths into multi-volume archives. Paths that are not
        /// volumes, and a lone .rar or .zip with no companions, are not part of
        /// any set. A set with volumes missing is still returned, with
        /// <see cref="ArchiveVolumeSet.MissingVolumes"/> filled in, so an
        /// incomplete download is reported instead of silently skipped.
        /// </summary>
        public static List<ArchiveVolumeSet> Find(IEnumerable<string> paths)
        {
            var groups = new Dictionary<string, List<Member>>(StringComparer.Ordinal);

            foreach (var path in paths)
            {
                var member = Classify(path);

                if (member == null)
                {
                    continue;
                }

                if (!groups.TryGetValue(member.GroupKey, out var group))
                {
                    group = new List<Member>();
                    groups[member.GroupKey] = group;
                }

                group.Add(member);
            }

            var sets = new List<ArchiveVolumeSet>();

            foreach (var group in groups.Values)
            {
                var set = BuildSet(group);

                if (set != null)
                {
                    sets.Add(set);
                }
            }

            return sets.OrderBy(s => s.FirstVolume, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Every path that belongs to a multi-volume archive but is not the one
        /// that stands for it. These are fragments: never an import unit and
        /// never a game file in their own right.
        /// </summary>
        public static HashSet<string> GetNonFirstVolumes(IEnumerable<string> paths)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var set in Find(paths))
            {
                foreach (var volume in set.Volumes)
                {
                    if (!string.Equals(volume, set.FirstVolume, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(volume);
                    }
                }
            }

            return result;
        }

        private static Member Classify(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            var fileName = Path.GetFileName(path);
            var directory = Path.GetDirectoryName(path) ?? string.Empty;

            var match = RarPartRegex.Match(fileName);

            if (match.Success)
            {
                return CreateMember(path, directory, ArchiveVolumeLayout.RarPart, match, null, ParseNumber(match.Groups["n"].Value));
            }

            match = SplitFileRegex.Match(fileName);

            if (match.Success)
            {
                return CreateMember(path, directory, ArchiveVolumeLayout.SplitFile, match, match.Groups["fmt"].Value.ToLowerInvariant(), ParseNumber(match.Groups["n"].Value));
            }

            match = RarOldVolumeRegex.Match(fileName);

            if (match.Success)
            {
                // name.rar is volume 1, name.r00 volume 2, ... name.r99 volume
                // 101, then name.s00 continues the count.
                var letterOffset = char.ToLowerInvariant(match.Groups["letter"].Value[0]) - 'r';
                var number = (letterOffset * 100) + int.Parse(match.Groups["n"].Value) + 2;

                return CreateMember(path, directory, ArchiveVolumeLayout.RarOld, match, null, number);
            }

            match = RarOldFirstRegex.Match(fileName);

            if (match.Success)
            {
                return CreateMember(path, directory, ArchiveVolumeLayout.RarOld, match, null, 1);
            }

            match = ZipOldVolumeRegex.Match(fileName);

            if (match.Success)
            {
                return CreateMember(path, directory, ArchiveVolumeLayout.ZipOld, match, null, ParseNumber(match.Groups["n"].Value));
            }

            match = ZipOldLastRegex.Match(fileName);

            if (match.Success)
            {
                return CreateMember(path, directory, ArchiveVolumeLayout.ZipOld, match, null, ZipLastNumber);
            }

            return null;
        }

        private static int ParseNumber(string digits)
        {
            return int.TryParse(digits, out var number) && number >= 1 && number <= MaxVolumeNumber ? number : -1;
        }

        private static Member CreateMember(string path, string directory, ArchiveVolumeLayout layout, Match match, string format, int number)
        {
            if (number < 1)
            {
                return null;
            }

            var baseName = match.Groups["base"].Value;

            return new Member
            {
                Path = path,
                Directory = directory,
                Layout = layout,
                BaseName = baseName,
                Format = format,
                Number = number,
                Digits = match.Groups["n"].Success ? match.Groups["n"].Value : string.Empty,
                GroupKey = $"{layout}|{directory}|{baseName.ToLowerInvariant()}|{format}"
            };
        }

        private static ArchiveVolumeSet BuildSet(List<Member> members)
        {
            var layout = members[0].Layout;

            // A lone name.rar or name.zip is an ordinary archive, a set only
            // once a companion volume shows up next to it. name.s00 on its own
            // is just a file; it only counts next to a name.rar or name.r00.
            if (layout == ArchiveVolumeLayout.RarOld && !members.Any(m => m.Number >= 2 && m.Number <= 101))
            {
                return null;
            }

            if (layout == ArchiveVolumeLayout.ZipOld && members.All(m => m.Number == ZipLastNumber))
            {
                return null;
            }

            // The same volume can be listed twice under different spellings
            // (part1.rar and part01.rar); the first one wins.
            var byNumber = members
                .GroupBy(m => m.Number)
                .ToDictionary(g => g.Key, g => g.OrderBy(m => m.Path, StringComparer.Ordinal).First());

            var numbered = byNumber.Keys.Where(n => n != ZipLastNumber).ToList();
            var highest = numbered.Count == 0 ? 0 : numbered.Max();
            var lowestMember = members.OrderBy(m => m.Number).First();

            var present = new List<string>();
            var missing = new List<string>();

            for (var number = 1; number <= highest; number++)
            {
                if (byNumber.TryGetValue(number, out var member))
                {
                    present.Add(member.Path);
                }
                else
                {
                    missing.Add(ExpectedFileName(layout, members, number));
                }
            }

            string firstVolume;

            if (layout == ArchiveVolumeLayout.ZipOld)
            {
                // The .zip holds the end of the archive but is the file the
                // reader opens first; the z01, z02 ... follow it.
                if (byNumber.TryGetValue(ZipLastNumber, out var last))
                {
                    firstVolume = last.Path;
                    present.Insert(0, last.Path);
                }
                else
                {
                    var name = ExpectedFileName(layout, members, ZipLastNumber);

                    firstVolume = Path.Combine(lowestMember.Directory, name);
                    missing.Add(name);
                }
            }
            else if (byNumber.TryGetValue(1, out var firstMember))
            {
                firstVolume = firstMember.Path;
            }
            else
            {
                firstVolume = Path.Combine(lowestMember.Directory, ExpectedFileName(layout, members, 1));
            }

            return new ArchiveVolumeSet(layout, firstVolume, present, missing);
        }

        private static string ExpectedFileName(ArchiveVolumeLayout layout, List<Member> members, int number)
        {
            var baseName = members[0].BaseName;

            switch (layout)
            {
                case ArchiveVolumeLayout.RarPart:
                    // Padded to the width the set already uses: part01..part12, not part1..part12.
                    var width = members.Any(m => m.Digits.StartsWith("0")) ? members.Max(m => m.Digits.Length) : 1;

                    return $"{baseName}.part{number.ToString().PadLeft(width, '0')}.rar";
                case ArchiveVolumeLayout.SplitFile:
                    return $"{baseName}.{members[0].Format}.{number.ToString().PadLeft(members.Max(m => m.Digits.Length), '0')}";
                case ArchiveVolumeLayout.RarOld:
                    if (number == 1)
                    {
                        return $"{baseName}.rar";
                    }

                    var letter = (char)('r' + ((number - 2) / 100));
                    var digits = ((number - 2) % 100).ToString("D2");

                    return $"{baseName}.{letter}{digits}";
                default:
                    return number == ZipLastNumber
                        ? $"{baseName}.zip"
                        : $"{baseName}.z{number:D2}";
            }
        }

        private class Member
        {
            public string Path { get; set; }
            public string Directory { get; set; }
            public ArchiveVolumeLayout Layout { get; set; }
            public string BaseName { get; set; }
            public string Format { get; set; }
            public int Number { get; set; }
            public string Digits { get; set; }
            public string GroupKey { get; set; }
        }
    }
}
