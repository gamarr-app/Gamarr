using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        public static List<string> GetFilesOrNone(this IDiskProvider diskProvider, string path, bool allDirectories, Logger logger)
        {
            try
            {
                return diskProvider.GetFiles(path, allDirectories).ToList();
            }
            catch (DirectoryNotFoundException)
            {
                logger.Debug("Folder '{0}' does not exist, treating it as empty", CleanseLogMessage.SanitizeLogParam(path));

                return new List<string>();
            }
        }
    }
}
