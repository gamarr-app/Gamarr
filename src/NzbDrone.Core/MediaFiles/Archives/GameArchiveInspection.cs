using System.Collections.Generic;
using System.Linq;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// The result of a cheap header-only peek into an archive-wrapped release:
    /// the archive on disk plus the single game file hiding inside it.
    /// Transient — it lives on <see cref="Parser.Model.LocalGame"/> for the
    /// duration of one import and is never persisted.
    /// </summary>
    public class GameArchiveInspection
    {
        /// <summary>
        /// The archive on disk. For a folder-shaped release this is the archive
        /// found inside the release folder, not the folder itself.
        /// </summary>
        public string ArchivePath { get; set; }

        /// <summary>
        /// Every file of the archive, in the order the archive reader opens them,
        /// starting with <see cref="ArchivePath"/>. More than one for a
        /// multi-volume set (name.part01.rar, name.7z.001, name.rar + name.r00);
        /// null or empty means <see cref="ArchivePath"/> alone.
        /// </summary>
        public List<string> Volumes { get; set; }

        /// <summary>
        /// The entry key of the game file inside the archive, e.g.
        /// "Kirby's Return to Dream Land Deluxe [0100...][v0].xci".
        /// <b>Null</b> in <see cref="ExtractWholeArchive"/> mode — there is no
        /// single entry then, the whole tree is the game.
        /// </summary>
        public string EntryName { get; set; }

        /// <summary>
        /// The <b>uncompressed</b> size of <see cref="EntryName"/>, or in
        /// <see cref="ExtractWholeArchive"/> mode the sum of every entry's
        /// uncompressed size. This is what the import pipeline must budget disk
        /// space and compare quality on — the compressed archive size is
        /// meaningless once extracted.
        /// </summary>
        public long EntrySize { get; set; }

        /// <summary>
        /// <see cref="EntrySize"/> is a lower bound, not the size: the archive
        /// records no size for a compressed file (a set made from a pipe), so the
        /// peek, which decodes nothing, could only count the packed data. The size
        /// to record is <see cref="ExtractedSize"/>, once the extraction has run.
        /// </summary>
        public bool IsSizeEstimate { get; set; }

        /// <summary>
        /// What the extraction wrote, in bytes: the whole tree in
        /// <see cref="ExtractWholeArchive"/> mode, else the one entry. Zero until it
        /// has run to the end.
        /// </summary>
        public long ExtractedSize { get; set; }

        /// <summary>
        /// Whole-archive mode: the archive is not one ROM file and the game's
        /// platform ships as a set of files (a PC installer tree, a console dump,
        /// a disc set), so every entry is extracted into the game folder and the
        /// folder itself becomes the game file — exactly the shape a plain
        /// folder-release import already produces.
        ///
        /// When false (the original behaviour) <see cref="EntryName"/> names the
        /// one ROM/disc image to pull out, and that file is the game file.
        /// </summary>
        public bool ExtractWholeArchive { get; set; }

        /// <summary>
        /// The keys of the files a whole-archive extraction unpacks. Empty for a
        /// single entry, which <see cref="EntryName"/> names.
        /// </summary>
        public List<string> EntryNames { get; set; } = new List<string>();

        /// <summary>
        /// Whole-archive mode: the uncompressed size of each entry that is not
        /// an ignored file, by entry key.
        /// </summary>
        public Dictionary<string, long> EntrySizes { get; set; } = new Dictionary<string, long>();

        /// <summary>
        /// The packages of a package release, each extracted on its own
        /// (<see cref="PackageArchiveSplit"/>). Null for any other archive.
        /// </summary>
        public List<GameArchiveInspection> Packages { get; set; }

        /// <summary>
        /// The files to open: <see cref="Volumes"/>, or the archive alone.
        /// </summary>
        public List<string> GetVolumes()
        {
            return Volumes != null && Volumes.Any() ? Volumes : new List<string> { ArchivePath };
        }

        public override string ToString()
        {
            return ExtractWholeArchive ? $"{ArchivePath}!*" : $"{ArchivePath}!{EntryName}";
        }
    }
}
