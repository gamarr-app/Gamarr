using System;
using System.Collections.Generic;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// Keeps the number of volume files held open at once under a limit, however
    /// many volumes a set has. The archive reader asks for every volume of a set
    /// up front, and a scene RAR set can run to hundreds of parts, so opening
    /// them all makes an import depend on the process's file descriptor limit
    /// (EMFILE, "No file descriptors available" on Linux). The streams of a pool
    /// open their file when first used and, when the limit is reached, the one
    /// used least recently lets go of its file and reopens it at the same
    /// position when it is used again.
    ///
    /// Not thread-safe, like the archive reader that uses it.
    /// </summary>
    internal sealed class VolumeHandlePool
    {
        // Enough that a reader moving from one volume to the next, or an entry
        // that spans a few, never reopens a file on every read.
        public const int DefaultOpenLimit = 16;

        private readonly LinkedList<PooledVolumeStream> _recent = new LinkedList<PooledVolumeStream>();

        public VolumeHandlePool(int openLimit)
        {
            if (openLimit < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(openLimit), openLimit, "A pool needs room for at least two files");
            }

            OpenLimit = openLimit;
        }

        public int OpenLimit { get; }

        /// <summary>The files open now.</summary>
        public int OpenCount => _recent.Count;

        /// <summary>The most files that have been open at the same moment.</summary>
        public int PeakOpenCount { get; private set; }

        /// <summary>
        /// Called before the stream opens or reads its file: it becomes the most
        /// recently used, and files beyond the limit are closed, least recently
        /// used first, so the stream never has more than the limit open with it.
        /// </summary>
        internal void Use(PooledVolumeStream stream)
        {
            if (stream.PoolNode != null)
            {
                _recent.Remove(stream.PoolNode);
                _recent.AddFirst(stream.PoolNode);

                return;
            }

            stream.PoolNode = _recent.AddFirst(stream);

            while (_recent.Count > OpenLimit)
            {
                var evicted = _recent.Last.Value;

                _recent.RemoveLast();
                evicted.PoolNode = null;
                evicted.CloseFile();
            }

            PeakOpenCount = Math.Max(PeakOpenCount, _recent.Count);
        }

        /// <summary>The stream no longer holds a file, because it was disposed or could not open one.</summary>
        internal void Release(PooledVolumeStream stream)
        {
            if (stream.PoolNode != null)
            {
                _recent.Remove(stream.PoolNode);
                stream.PoolNode = null;
            }
        }
    }
}
