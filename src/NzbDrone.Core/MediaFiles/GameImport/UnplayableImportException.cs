using System;

namespace NzbDrone.Core.MediaFiles.GameImport
{
    /// <summary>
    /// The import would put something in the game folder that cannot be played
    /// (an archive nothing extracted). Raised before the game's existing file is
    /// touched: replacing a working file with a file that does not work, with the
    /// recycle bin off, is data loss.
    /// </summary>
    public class UnplayableImportException : Exception
    {
        public UnplayableImportException(string message)
            : base(message)
        {
        }
    }
}
