using System.IO;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Common.Disk
{
    /// <summary>
    /// A transfer or replacement whose source and destination are one file or
    /// folder on disk reached through two paths (a network share and the drive
    /// mapped to it, a bind mount, a symlink). Carrying it out would delete the
    /// only copy, so it is refused. It describes the user's path setup, not a
    /// Gamarr fault.
    /// </summary>
    public class SameFileOnDiskException : IOException, IEnvironmentalException
    {
        public SameFileOnDiskException(string message)
            : base(message)
        {
        }
    }
}
