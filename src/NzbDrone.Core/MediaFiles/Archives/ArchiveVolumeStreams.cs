using System;
using System.Collections.Generic;
using System.IO;

namespace NzbDrone.Core.MediaFiles.Archives
{
    internal static class ArchiveVolumeStreams
    {
        /// <summary>
        /// One stream for each volume, in the order given, all drawing on
        /// <paramref name="pool"/>: none of them holds a file open until it is
        /// read, and the pool keeps the number open at once under its limit.
        /// Handing these to the archive reader instead of the file names keeps a
        /// set of any size from running out of file descriptors, since the reader
        /// itself opens every file of a set up front. Disposing the streams is
        /// the caller's, the reader leaves them open (see <see cref="Dispose"/>).
        /// </summary>
        /// <param name="volumes">The volume files, first volume first.</param>
        /// <param name="patches">Corrected stretches of volumes, by volume path, see <see cref="PatchedVolumeStream"/>; null for none.</param>
        /// <param name="pool">The pool the streams share.</param>
        public static List<Stream> Open(IReadOnlyList<string> volumes, IReadOnlyDictionary<string, List<RarHeaderPatch>> patches, VolumeHandlePool pool)
        {
            var streams = new List<Stream>(volumes.Count);

            foreach (var volume in volumes)
            {
                Stream stream = new PooledVolumeStream(pool, volume);

                if (patches != null && patches.TryGetValue(volume, out var found))
                {
                    stream = new PatchedVolumeStream(stream, found);
                }

                streams.Add(stream);
            }

            return streams;
        }

        /// <summary>
        /// Dispose every stream, each one even when another fails: closing a file
        /// that was only read from has nothing to report, and one that does must
        /// not leave the rest of a set's files open.
        /// </summary>
        public static void Dispose(IEnumerable<Stream> streams)
        {
            foreach (var stream in streams)
            {
                try
                {
                    stream.Dispose();
                }
                catch (Exception)
                {
                    // Nothing was written, so nothing is lost.
                }
            }
        }
    }
}
