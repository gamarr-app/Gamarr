using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// What a file is to the game archive handling, told from its name alone.
    /// </summary>
    public static class GameArchiveFiles
    {
        /// <summary>
        /// Container formats we will look inside. Deliberately short.
        /// </summary>
        public static readonly HashSet<string> ContainerExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            ".7z",
            ".rar",
            ".zip"
        };

        /// <summary>
        /// Entry formats worth extracting: console ROM/disc images that are a
        /// single self-contained file. PC payloads (.iso, .exe, .msi, .bin/.cue,
        /// repack .dat) are excluded on purpose — those archives hold a whole
        /// installer tree that must not be collapsed into one file.
        /// </summary>
        public static readonly HashSet<string> ExtractableEntryExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            // Nintendo Switch — the case this was built for; ownfoil only reads these three
            ".nsp",
            ".nsz",
            ".xci",

            // Nintendo Switch 2 package container (base + updates in one file)
            ".nup",

            // Handhelds / older Nintendo
            ".3ds",
            ".cia",
            ".dsi",
            ".fds",
            ".gb",
            ".gba",
            ".gbc",
            ".nds",
            ".nes",
            ".sfc",
            ".smc",

            // Nintendo 64 / GameCube / Wii
            ".ciso",
            ".gcz",
            ".n64",
            ".rvz",
            ".v64",
            ".wbfs",
            ".z64",

            // Sega / Atari / NEC / SNK / Bandai
            ".32x",
            ".a26",
            ".a52",
            ".a78",
            ".chd",
            ".gen",
            ".gg",
            ".lnx",
            ".md",
            ".ngc",
            ".ngp",
            ".pce",
            ".sg",
            ".sms",
            ".ws",
            ".wsc"
        };

        // Scene releases ship proof photos and sample clips in folders of these
        // names. They are not part of the game, so an archive inside one is not
        // a second archive.
        private static readonly Regex ReleaseExtraFolderRegex = new (@"(^|[\\/])(samples?|proofs?)([\\/]|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public static bool IsContainer(string path)
        {
            return path.IsNotNullOrWhiteSpace() && ContainerExtensions.Contains(Path.GetExtension(path));
        }

        /// <summary>
        /// A container, or a volume of a multi-volume archive. Neither is ever a
        /// game file to be copied across as it is.
        /// </summary>
        public static bool IsArchiveFile(string path)
        {
            return IsContainer(path) || ArchiveVolumes.IsVolumeFileName(path);
        }

        public static bool IsInReleaseExtraFolder(string folder, string file)
        {
            var root = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var directory = Path.GetDirectoryName(file);

            if (directory == null || directory.Length <= root.Length || !directory.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return ReleaseExtraFolderRegex.IsMatch(directory.AsSpan(root.Length));
        }
    }
}
