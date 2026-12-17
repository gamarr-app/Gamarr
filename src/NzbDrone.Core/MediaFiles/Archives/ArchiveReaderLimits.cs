using System;
using SharpCompress.Common;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// The size limits of the archive reader, set deliberately instead of left at
    /// the library's defaults.
    ///
    /// Since SharpCompress 0.50.9 the reader refuses an archive whose
    /// decompression dictionary (RAR 5, LZMA, LZMA2, PPMd) is larger than a
    /// process-wide limit, 64 MiB by default, so that a hostile header cannot make
    /// it allocate gigabytes. The library says the limits are to be set once at
    /// startup. Release archives are untrusted input, so the limits stay, but 64 MiB
    /// is small for what the stock tools offer, and a game release is the kind of
    /// archive that is packed with a large dictionary on purpose.
    ///
    /// 1 GiB is the largest RAR 5 window the reader can hold at all (windows are
    /// powers of two and it keeps them in one array) and the most WinRAR offered
    /// before version 7, so every such release still extracts. The LZMA2 window
    /// grows with the data actually produced, so there a hostile header alone
    /// costs nothing; RAR 5 and PPMd allocate what the header asks for. An archive
    /// that wants more is refused with a reason
    /// (<see cref="IsDictionaryRefusal"/>) that sends the user to extract it by
    /// hand.
    ///
    /// RAR 4 is left at its own limit, 4 MiB, which is the largest window the
    /// format has, and Zstandard at the library's 128 MiB: neither is a format a
    /// game release comes in.
    /// </summary>
    internal static class ArchiveReaderLimits
    {
        /// <summary>
        /// The largest dictionary or model size, in bytes, the reader accepts for
        /// RAR 5, LZMA, LZMA2 and PPMd.
        /// </summary>
        public const long MaxDictionaryBytes = 1024L * 1024 * 1024;

        /// <summary>
        /// Set the reader's limits. The limits are process-wide and the only
        /// archive reading in Gamarr goes through <see cref="GameArchiveService"/>,
        /// which calls this before it first opens an archive.
        /// </summary>
        public static void Apply()
        {
            DictionarySizeLimits.Rar5 = MaxDictionaryBytes;
            DictionarySizeLimits.Lzma = MaxDictionaryBytes;
            DictionarySizeLimits.Lzma2 = MaxDictionaryBytes;
            DictionarySizeLimits.Ppmd = MaxDictionaryBytes;
        }

        /// <summary>
        /// Whether the reader refused the archive for one of the limits above. It
        /// has no exception type of its own for this, only the message: the
        /// dictionary check says "... dictionary size N is invalid or exceeds the
        /// maximum of M bytes" (RAR, LZMA, PPMd) and the LZMA2 history check "LZMA2
        /// dictionary history needs at least N bytes, exceeding the configured
        /// limit of M bytes" (DictionarySizeLimits in SharpCompress 0.50.12).
        /// LZMA2 only reaches its limit once an archive has produced that much
        /// output, so it can fail in the middle of an extraction and not at the
        /// start.
        /// </summary>
        public static bool IsDictionaryRefusal(Exception ex)
        {
            if (ex is not InvalidFormatException)
            {
                return false;
            }

            return ex.Message.Contains("dictionary", StringComparison.OrdinalIgnoreCase) &&
                   (ex.Message.Contains("exceeds the maximum of", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("exceeding the configured limit", StringComparison.OrdinalIgnoreCase));
        }
    }
}
