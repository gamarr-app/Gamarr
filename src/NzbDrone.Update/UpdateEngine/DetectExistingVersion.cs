using System;
using System.IO;
using NLog;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Update.UpdateEngine
{
    public interface IDetectExistingVersion
    {
        string GetExistingVersion(string targetFolder);
    }

    public class DetectExistingVersion : IDetectExistingVersion
    {
        private readonly Logger _logger;

        public DetectExistingVersion(Logger logger)
        {
            _logger = logger;
        }

        public string GetExistingVersion(string targetFolder)
        {
            try
            {
                var targetAssembly = targetFolder.GetProgramFolderMarkerPath();

                if (File.Exists(targetAssembly))
                {
                    var versionInfo = System.Diagnostics.FileVersionInfo.GetVersionInfo(targetAssembly);

                    return versionInfo.ProductVersion;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to get existing version from {0}", targetFolder);
            }

            return "(unknown)";
        }
    }
}
