using System;
using System.Collections.Generic;
using System.IO;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// A read-only view of a volume with some stretches of it replaced, which is
    /// how the headers <see cref="RarVolumeWalker"/> corrected reach the archive
    /// reader without a byte of the volume on disk being touched and without
    /// reaching into the reader. The corrections never change a length, so every
    /// offset in the volume stays where it was.
    /// </summary>
    internal sealed class PatchedVolumeStream : Stream
    {
        private readonly Stream _inner;
        private readonly List<RarHeaderPatch> _patches;

        public PatchedVolumeStream(Stream inner, List<RarHeaderPatch> patches)
        {
            _inner = inner;
            _patches = patches;
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var start = _inner.Position;
            var read = _inner.Read(buffer, offset, count);

            foreach (var patch in _patches)
            {
                var overlapStart = Math.Max(start, patch.Offset);
                var overlapEnd = Math.Min(start + read, patch.Offset + patch.Bytes.Length);

                if (overlapStart < overlapEnd)
                {
                    Buffer.BlockCopy(patch.Bytes, (int)(overlapStart - patch.Offset), buffer, offset + (int)(overlapStart - start), (int)(overlapEnd - overlapStart));
                }
            }

            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
