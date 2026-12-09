using System;
using System.Collections.Generic;
using System.IO;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// The bytes of a <see cref="StoredRarEntry"/>, read one part after the
    /// other. Never reads past the end of a part, and a volume that turns out
    /// shorter than its header said fails the read instead of ending it quietly.
    /// </summary>
    internal sealed class StoredRarStream : Stream
    {
        private readonly List<StoredRarEntry.Part> _parts;
        private FileStream _current;
        private int _nextPart;
        private long _remaining;
        private long _position;

        public StoredRarStream(List<StoredRarEntry.Part> parts)
        {
            _parts = parts;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == 0)
            {
                return 0;
            }

            while (true)
            {
                if (_current == null)
                {
                    if (_nextPart >= _parts.Count)
                    {
                        return 0;
                    }

                    var part = _parts[_nextPart++];

                    _current = new FileStream(part.Volume, FileMode.Open, FileAccess.Read, FileShare.Read);
                    _current.Seek(part.Offset, SeekOrigin.Begin);
                    _remaining = part.Length;
                }

                if (_remaining == 0)
                {
                    _current.Dispose();
                    _current = null;

                    continue;
                }

                var read = _current.Read(buffer, offset, (int)Math.Min(count, _remaining));

                if (read == 0)
                {
                    throw new EndOfStreamException("A volume of the archive is shorter than its header says");
                }

                _remaining -= read;
                _position += read;

                return read;
            }
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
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
            if (disposing && _current != null)
            {
                _current.Dispose();
                _current = null;
            }

            base.Dispose(disposing);
        }
    }
}
