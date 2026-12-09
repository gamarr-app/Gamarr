using System.Collections.Generic;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// What the block headers of a RAR set say about its files, found by
    /// <see cref="RarVolumeWalker"/> without decoding a byte of data. The archive
    /// reader we use stays the one that reads the data; this is the second opinion
    /// it cannot give about a file whose header records no size: how the file is
    /// stored, how much packed data it has, whether the volumes hold all of it,
    /// and which headers must be corrected for the reader to cope.
    /// </summary>
    internal sealed class RarVolumeLayout
    {
        /// <summary>
        /// The volumes are a RAR 5 set. Its headers are not walked: the reader
        /// copes with its "size not known" flag as it is.
        /// </summary>
        public bool IsRar5 { get; set; }

        /// <summary>
        /// Why the volumes could not be walked to the end, phrased to follow
        /// "cannot be read:" and fit for the user; null when they could.
        /// </summary>
        public string Problem { get; set; }

        /// <summary>
        /// Every file of a RAR 1.5-4 set, in archive order, each with the parts
        /// of it that the volumes hold.
        /// </summary>
        public List<RarFileLayout> Files { get; } = new List<RarFileLayout>();

        /// <summary>
        /// The header corrections the reader needs, by volume: file headers whose
        /// size fields read as a negative number, which the reader takes to mean
        /// "nothing to decode".
        /// </summary>
        public Dictionary<string, List<RarHeaderPatch>> Patches { get; } = new Dictionary<string, List<RarHeaderPatch>>();
    }

    /// <summary>
    /// One file of a RAR 1.5-4 set, however many volumes it runs through.
    /// </summary>
    internal sealed class RarFileLayout
    {
        /// <summary>
        /// The CRC-32 of the whole file, from the header of its last part.
        /// </summary>
        public long Crc { get; set; }

        /// <summary>
        /// The last part was reached, so the volumes hold the whole file.
        /// </summary>
        public bool IsComplete { get; set; }

        /// <summary>
        /// Every part is stored, not compressed, and none is encrypted: the
        /// packed data is the file.
        /// </summary>
        public bool IsStored { get; set; } = true;

        public bool IsEncrypted { get; set; }

        /// <summary>
        /// Some part is flagged as depending on the files before it.
        /// </summary>
        public bool IsSolid { get; set; }

        /// <summary>
        /// The first part's header records no usable uncompressed size.
        /// </summary>
        public bool SizeUnknown { get; set; }

        /// <summary>
        /// The RAR version needed to unpack the file (15, 20, 26, 29, 36).
        /// </summary>
        public int UnpackVersion { get; set; }

        /// <summary>
        /// The packed data of every part together.
        /// </summary>
        public long PackedSize { get; set; }
    }

    /// <summary>
    /// Replacement bytes for a stretch of a volume.
    /// </summary>
    internal sealed class RarHeaderPatch
    {
        public long Offset { get; set; }

        public byte[] Bytes { get; set; }
    }
}
