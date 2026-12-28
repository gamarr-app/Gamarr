using System;
using System.IO;
using System.Text.RegularExpressions;
using NzbDrone.Common.EnvironmentInfo;

namespace NzbDrone.Common.Extensions
{
    // The path helpers Radarr does not have.
    public static class GamarrPathExtensions
    {
        private static readonly Regex RepeatedUnixSeparatorRegex = new Regex(@"/{2,}", RegexOptions.Compiled);
        private static readonly Regex RepeatedWindowsSeparatorRegex = new Regex(@"(?<separator>[\\/])[\\/]+", RegexOptions.Compiled);

        /// <summary>
        /// Like <see cref="PathExtensions.GetRelativePath"/> but total: returns an empty string
        /// when the child IS the parent or does not sit under it, instead of
        /// throwing NotParentException. For callers that only use
        /// the result as a cosmetic subfolder (recycle bin placement) or where
        /// the child legitimately can be the parent (a flat library whose game
        /// path is the root itself).
        /// </summary>
        public static string GetRelativePathOrEmpty(this string parentPath, string childPath)
        {
            if (parentPath.IsNullOrWhiteSpace() || childPath.IsNullOrWhiteSpace() || !parentPath.IsParentPath(childPath))
            {
                return string.Empty;
            }

            return parentPath.GetRelativePath(childPath);
        }

        /// <summary>
        /// Collapses repeated separators and drops trailing ones, changing nothing else.
        /// Unlike <see cref="PathExtensions.GetCleanPath"/> it never converts one slash into the other: a
        /// backslash is a legal character in a Unix file name, so converting it in a stored
        /// path would point at a different folder.
        /// </summary>
        public static string CollapseSeparators(this string path)
        {
            if (path.IsNullOrWhiteSpace())
            {
                return path;
            }

            if (OsInfo.IsNotWindows && path.StartsWith('/'))
            {
                var unixPath = RepeatedUnixSeparatorRegex.Replace(path, "/");

                return unixPath == "/" ? unixPath : unixPath.TrimEnd('/');
            }

            // The first two characters can be the start of a UNC path, where the repetition is meaningful.
            var prefixLength = Math.Min(2, path.Length);
            var windowsPath = RepeatedWindowsSeparatorRegex.Replace(path, "${separator}", -1, prefixLength);

            // A drive root keeps its separator: "C:" alone means the current folder on that drive.
            return windowsPath.Length <= 3 ? windowsPath : windowsPath.TrimEnd('\\', '/');
        }

        // Every package has this next to the executable, whatever the platform or
        // host, so a folder without it is not Gamarr's program folder.
        public static string GetProgramFolderMarkerPath(this string programFolder)
        {
            return Path.Combine(programFolder, "Gamarr.Common.dll");
        }
    }
}
