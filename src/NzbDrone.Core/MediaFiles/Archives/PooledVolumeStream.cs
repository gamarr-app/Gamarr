using System;
using System.Collections.Generic;
using System.IO;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// A read-only stream over one volume file that holds the file open only while
    /// it is in use, see <see cref="VolumeHandlePool"/>. Opening it, getting its
    /// length and moving its position cost no file descriptor; a read does, and
    /// the file is closed again if the pool needs the descriptor for another
    /// volume. The position is kept across that, so to the reader it behaves as
    /// one plain, seekable file stream.
    /// </summary>
    internal sealed class PooledVolumeStream : Stream
    {
        private readonly VolumeHandlePool _pool;
        private readonly string _path;
        private FileStream _file;
        private long _position;
        private long? _length;
        private bool _disposed;

        public PooledVolumeStream(VolumeHandlePool pool, string path)
        {
            _pool = pool;
            _path = path;
        }

        public override bool CanRead => !_disposed;

        public override bool CanSeek => !_disposed;

        public override bool CanWrite => false;

        public override long Length
        {
            get
            {
                ThrowIfDisposed();

                _length ??= _file?.Length ?? new FileInfo(_path).Length;

                return _length.Value;
            }
        }

        public override long Position
        {
            get
            {
                ThrowIfDisposed();

                return _file?.Position ?? _position;
            }

            set
            {
                ThrowIfDisposed();

                if (value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "The position cannot be negative");
                }

                // A closed file is not reopened only to move: the position is
                // applied when it is next read.
                if (_file != null)
                {
                    _file.Position = value;
                }
                else
                {
                    _position = value;
                }
            }
        }

        internal LinkedListNode<PooledVolumeStream> PoolNode { get; set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return OpenFile().Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            return OpenFile().Read(buffer);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => Position + offset,
                SeekOrigin.End => Length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, null)
            };

            if (target < 0)
            {
                throw new IOException($"An attempt was made to move the position before the beginning of '{Path.GetFileName(_path)}'");
            }

            Position = target;

            return target;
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

        /// <summary>Let go of the file, keeping the position. Called by the pool.</summary>
        internal void CloseFile()
        {
            if (_file == null)
            {
                return;
            }

            _position = _file.Position;
            _length ??= _file.Length;

            var file = _file;

            _file = null;
            file.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;

                _pool.Release(this);

                var file = _file;

                _file = null;
                file?.Dispose();
            }

            base.Dispose(disposing);
        }

        private FileStream OpenFile()
        {
            ThrowIfDisposed();

            // Make room before opening, so the pool's limit holds at every moment.
            _pool.Use(this);

            if (_file != null)
            {
                return _file;
            }

            try
            {
                var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);

                try
                {
                    file.Position = _position;
                }
                catch (Exception)
                {
                    file.Dispose();

                    throw;
                }

                _file = file;
            }
            catch (Exception)
            {
                _pool.Release(this);

                throw;
            }

            return _file;
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }
    }
}
