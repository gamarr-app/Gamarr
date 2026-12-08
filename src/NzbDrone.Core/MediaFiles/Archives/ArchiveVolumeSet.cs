using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NzbDrone.Core.MediaFiles.Archives
{
    public enum ArchiveVolumeLayout
    {
        /// <summary>
        /// A single, self-contained archive file. Not a set.
        /// </summary>
        Single,

        /// <summary>
        /// name.part01.rar, name.part02.rar, ...
        /// </summary>
        RarPart,

        /// <summary>
        /// name.rar, name.r00, name.r01, ... (name.s00 after name.r99)
        /// </summary>
        RarOld,

        /// <summary>
        /// name.zip is the last volume; name.z01, name.z02, ... come before it.
        /// </summary>
        ZipOld,

        /// <summary>
        /// One archive cut into raw pieces: name.7z.001, name.zip.001, name.rar.001, ...
        /// </summary>
        SplitFile
    }

    /// <summary>
    /// One archive that arrives in several files: every volume found on disk, in
    /// the order the archive reader wants them, and the volumes that should be
    /// there but are not. Built from file names alone, no disk access.
    /// </summary>
    public class ArchiveVolumeSet
    {
        private const int MaxMissingShown = 5;

        public ArchiveVolumeSet(ArchiveVolumeLayout layout, string firstVolume, List<string> volumes, List<string> missingVolumes)
        {
            Layout = layout;
            FirstVolume = firstVolume;
            Volumes = volumes;
            MissingVolumes = missingVolumes;
        }

        public ArchiveVolumeLayout Layout { get; }

        /// <summary>
        /// The volume the import is keyed on: the path that stands for the whole
        /// set. For name.zip + name.z01 that is name.zip, which is the last volume
        /// in the byte stream but the one the archive reader opens first. When the
        /// real first volume is missing this is the path it would have had.
        /// </summary>
        public string FirstVolume { get; }

        /// <summary>
        /// The volumes present on disk, in reader order, starting with
        /// <see cref="FirstVolume"/> when that exists.
        /// </summary>
        public List<string> Volumes { get; }

        /// <summary>
        /// File names of volumes that are absent, in volume order.
        /// </summary>
        public List<string> MissingVolumes { get; }

        public bool IsVolumeSet => Layout != ArchiveVolumeLayout.Single;

        public bool IsComplete => MissingVolumes.Count == 0;

        public string DisplayName => Path.GetFileName(FirstVolume);

        /// <summary>
        /// "Archive 'Game.part01.rar' (6 volumes)" or "Archive 'Game.zip'".
        /// </summary>
        public string Describe()
        {
            return Describe(FirstVolume, Volumes.Count);
        }

        public static string Describe(string firstVolume, int volumeCount)
        {
            var name = Path.GetFileName(firstVolume);

            return volumeCount > 1
                ? $"Archive set '{name}' ({volumeCount} volumes)"
                : $"Archive '{name}'";
        }

        public string DescribeMissingVolumes()
        {
            var shown = string.Join(", ", MissingVolumes.Take(MaxMissingShown));

            return MissingVolumes.Count > MaxMissingShown
                ? $"{shown} and {MissingVolumes.Count - MaxMissingShown} more"
                : shown;
        }

        /// <summary>
        /// Whether the file is one of this set's volumes. Compared by file name:
        /// the volumes of a set always sit in one directory.
        /// </summary>
        public bool ContainsFile(string path)
        {
            var name = Path.GetFileName(path);

            return Volumes.Any(v => string.Equals(Path.GetFileName(v), name, StringComparison.OrdinalIgnoreCase)) ||
                   string.Equals(Path.GetFileName(FirstVolume), name, StringComparison.OrdinalIgnoreCase);
        }

        public static ArchiveVolumeSet ForSingle(string path)
        {
            return new ArchiveVolumeSet(ArchiveVolumeLayout.Single, path, new List<string> { path }, new List<string>());
        }
    }
}
