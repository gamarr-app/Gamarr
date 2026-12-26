using System;
using System.IO;
using System.Linq;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    /// <summary>
    /// The game version a manual import shows and imports with.
    /// </summary>
    internal static class ManualImportVersion
    {
        public static string GetVersionString(LocalGame localGame)
        {
            var version = localGame.GameVersion;

            if (version?.HasValue == true)
            {
                return version.ToString();
            }

            var filenameVersion = QualityParser.ParseGameVersion(Path.GetFileName(localGame.Path));

            return filenameVersion.HasValue ? filenameVersion.ToString() : null;
        }

        public static GameVersion ParseManualVersion(string version, string path)
        {
            if (GameVersion.TryParse(version, out var parsedVersion))
            {
                return parsedVersion;
            }

            var filenameVersion = QualityParser.ParseGameVersion(Path.GetFileName(path));

            return filenameVersion.HasValue ? filenameVersion : null;
        }

        public static GameVersion GetFolderVersion(IDiskProvider diskProvider, string path)
        {
            if (!diskProvider.FolderExists(path))
            {
                return null;
            }

            // Ordered so the result doesn't depend on filesystem enumeration
            // order when several files inside carry version tokens.
            return diskProvider.GetFiles(path, true)
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                .Select(file => QualityParser.ParseGameVersion(Path.GetFileName(file)))
                .FirstOrDefault(version => version.HasValue);
        }
    }
}
