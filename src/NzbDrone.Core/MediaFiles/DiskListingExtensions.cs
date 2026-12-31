using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Instrumentation;

namespace NzbDrone.Core.MediaFiles
{
    public static class DiskListingExtensions
    {
        // A folder that is not there holds no files. A game that was just added
        // has no folder until something is imported into it, and a folder can
        // vanish between the caller's check and the enumeration; either one used
        // to surface as a DirectoryNotFoundException from the enumerator (a 500
        // from the manual import listing).
        public static List<string> GetFilesOrNone(this IDiskProvider diskProvider, string path, bool allDirectories, Logger logger, ConcurrentDictionary<string, bool> warnedFiles)
        {
            try
            {
                var files = new List<string>();

                foreach (var file in diskProvider.GetFiles(path, allDirectories))
                {
                    if (!diskProvider.HasUnopenableName(file))
                    {
                        files.Add(file);
                    }
                    else if (warnedFiles.TryAdd(file, true))
                    {
                        logger.Warn("Skipping '{0}': the name of the file, or of a folder it is in, contains characters that aren't valid UTF-8, so Gamarr can't open it. Rename it.", CleanseLogMessage.SanitizeLogParam(file));
                    }
                }

                return files;
            }
            catch (DirectoryNotFoundException)
            {
                logger.Debug("Folder '{0}' does not exist, treating it as empty", CleanseLogMessage.SanitizeLogParam(path));

                return new List<string>();
            }
        }

        // .NET lists a name that is not valid UTF-8 with U+FFFD in place of the bad
        // bytes, and that string names nothing on disk. A name can also really
        // hold U+FFFD, so the disk is asked, but only about such a name.
        public static bool HasUnopenableName(this IDiskProvider diskProvider, string path)
        {
            return path.Contains('\uFFFD') && !diskProvider.FileExists(path);
        }
    }
}
