using System;
using NLog;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport
{
    /// <summary>
    /// Why a file the scan listed could not be judged because of the disk it is
    /// on, not because of the import.
    /// </summary>
    internal static class FileAccessRejection
    {
        // The path was listed by the scan but is gone by the time it is read: something
        // outside Gamarr (an unpacker cleaning up its archive, the download client removing
        // the job, the user) moved or deleted it in between. That is a race with the
        // filesystem, not a fault in the import, so reject it for what it is; the next scan
        // sees the folder as it now stands.
        public static ImportRejection Removed(LocalGame localGame, Logger logger)
        {
            logger.Warn("Couldn't import {0}: it was removed or moved before it could be read", localGame.Path);

            return new ImportRejection(ImportRejectionReason.FileMissing, "File was removed or moved before it could be imported");
        }

        // Permissions, a dropped mount or a failing disk: nothing in Gamarr can fix it, so
        // the rejection carries the system's own reason for the user to act on.
        public static ImportRejection Unreadable(LocalGame localGame, Exception ex, Logger logger)
        {
            logger.Warn(ex, "Couldn't import {0}: it could not be read from disk", localGame.Path);

            return new ImportRejection(ImportRejectionReason.FileUnreadable, $"Could not be read from disk, check its permissions and the health of the drive: {ex.Message}");
        }
    }
}
