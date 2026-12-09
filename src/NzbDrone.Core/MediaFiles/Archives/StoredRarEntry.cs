using System.Collections.Generic;
using System.IO;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// A file of a RAR 1.5-4 archive that is stored, not compressed, found by
    /// <see cref="StoredRarReader"/>. Its bytes are in the volumes exactly as they
    /// are in the file, so it can be read back without a RAR decoder, and its
    /// size is the sum of what the volumes hold of it.
    /// </summary>
    public class StoredRarEntry
    {
        /// <summary>
        /// Where each piece of the file is, in file order: one per volume it
        /// runs through.
        /// </summary>
        public List<Part> Parts { get; } = new List<Part>();

        /// <summary>
        /// The size of the file: the data of every part together.
        /// </summary>
        public long Size { get; set; }

        /// <summary>
        /// The CRC-32 of the whole file, from the header of its last part.
        /// </summary>
        public long Crc { get; set; }

        /// <summary>
        /// The last part was reached, so the volumes hold the whole file.
        /// </summary>
        public bool IsComplete { get; set; }

        /// <summary>
        /// Every part is stored and none is encrypted.
        /// </summary>
        public bool IsReadable { get; set; } = true;

        /// <summary>
        /// The file's bytes, read straight from the volumes.
        /// </summary>
        public Stream Open()
        {
            return new StoredRarStream(Parts);
        }

        public class Part
        {
            public string Volume { get; set; }
            public long Offset { get; set; }
            public long Length { get; set; }
        }
    }
}
