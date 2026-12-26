using System;
using System.IO;
using SharpCompress.Common;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// How a failure of the archive reader is put to the user.
    /// </summary>
    internal static class ArchiveFailure
    {
        public const string CheckByHand = "The data is not necessarily damaged: check the set with 7-Zip or unrar and extract it by hand";

        /// <summary>
        /// A user-facing reason for a failure the archive reader reports, phrased
        /// to follow the archive's name ("Archive 'x.rar' is password protected"),
        /// or null when it is not one we can put a name to.
        /// </summary>
        public static string Describe(Exception ex)
        {
            if (ex is SharpCompress.Common.CryptographicException)
            {
                return "is password protected, Gamarr cannot extract it";
            }

            if (ex is IncompleteArchiveException || ex is MultiVolumeExtractionException)
            {
                return "is incomplete, one or more of its volumes are missing or truncated";
            }

            if (ex is EndOfStreamException)
            {
                return "ended unexpectedly, one of its volumes is probably truncated";
            }

            if (ArchiveReaderLimits.IsDictionaryRefusal(ex))
            {
                return $"needs a larger compression dictionary than the {ArchiveReaderLimits.MaxDictionaryBytes / (1024 * 1024)} MiB Gamarr's archive reader accepts, so Gamarr cannot extract it. If the archive is sound, extract it by hand with 7-Zip or unrar";
            }

            if (ex is InvalidFormatException && ex.Message.StartsWith("Unknown Rar Header", StringComparison.OrdinalIgnoreCase))
            {
                return "has a block of an old RAR kind (an old-style comment or authenticity block) that Gamarr's archive reader does not know, extract it by hand with 7-Zip or unrar";
            }

            if (ex is InvalidFormatException && ex.Message.Contains("rar header crc", StringComparison.OrdinalIgnoreCase))
            {
                return "has a block header that fails its own CRC check, so Gamarr's archive reader gives up on it: the archive is damaged, or was written by a tool whose headers it does not accept. Check it with 7-Zip or unrar";
            }

            if (ex is InvalidFormatException || ex is InvalidDataException)
            {
                return ex.Message.Contains("crc", StringComparison.OrdinalIgnoreCase)
                    ? "failed its CRC check, the archive data is damaged"
                    : $"is damaged or is not a valid archive ({ex.Message})";
            }

            if ((ex is ArchiveOperationException || ex is InvalidOperationException) && ex.Message.Contains("Cannot determine compressed stream type", StringComparison.OrdinalIgnoreCase))
            {
                return "is not a valid archive";
            }

            return null;
        }
    }
}
