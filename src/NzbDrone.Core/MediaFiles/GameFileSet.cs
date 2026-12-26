using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// Recognises files that are one game and mean nothing apart, by what only
    /// such a set carries: the boot program or system folder of a dumped console
    /// game, or the sheet of a disc image in tracks.
    /// </summary>
    public static class GameFileSet
    {
        private static readonly HashSet<string> MarkerFiles = new (StringComparer.OrdinalIgnoreCase)
        {
            "default.xbe",
            "default.xex",
            "eboot.bin"
        };

        private static readonly HashSet<string> MarkerFolders = new (StringComparer.OrdinalIgnoreCase)
        {
            "PS3_GAME",
            "sce_sys"
        };

        private static readonly HashSet<string> MarkerExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            ".cue",
            ".gdi",
            ".rpx"
        };

        /// <param name="relativePaths">The files of a folder or an archive, relative to it.</param>
        public static bool IsOneGame(IEnumerable<string> relativePaths)
        {
            return relativePaths.Any(IsMarker);
        }

        private static bool IsMarker(string relativePath)
        {
            var segments = relativePath.Split('/', '\\');
            var name = segments[^1];

            return MarkerFiles.Contains(name) ||
                   MarkerExtensions.Contains(Path.GetExtension(name)) ||
                   segments.Take(segments.Length - 1).Any(MarkerFolders.Contains);
        }
    }
}
