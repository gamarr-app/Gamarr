using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Archives.Rar;
using SharpCompress.Common;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// Opens the archives Gamarr reads, all of them, single files and
    /// multi-volume sets alike.
    /// </summary>
    internal static class GameArchiveReader
    {
        static GameArchiveReader()
        {
            // The archive reader's dictionary limits are process-wide and must be
            // set before it first opens an archive.
            ArchiveReaderLimits.Apply();
        }

        /// <summary>
        /// The archive reader for the given files. More than one file means a
        /// multi-volume set, which the reader takes in the order given; the
        /// names were already checked for gaps, so it is handed exactly the
        /// volumes that exist instead of searching for them itself.
        ///
        /// The reader opens every volume of a set at once when given file names,
        /// and a RAR set can have hundreds of parts, which runs the process out of
        /// file descriptors (EMFILE) and leaks the ones it had opened when that
        /// happens. It is given streams that open their file only while in use
        /// instead (<see cref="VolumeHandlePool"/>), and they are closed by
        /// <see cref="OpenedArchive"/> on every path, this one included.
        /// </summary>
        public static OpenedArchive Open(IReadOnlyList<string> volumes, int openVolumeLimit)
        {
            var streams = ArchiveVolumeStreams.Open(volumes, null, new VolumeHandlePool(openVolumeLimit));

            try
            {
                return new OpenedArchive(ArchiveFactory.OpenArchive(streams), streams);
            }
            catch (Exception)
            {
                ArchiveVolumeStreams.Dispose(streams);

                throw;
            }
        }

        /// <summary>
        /// The archive reader for an extraction. A RAR file header that records no
        /// size (all ones) reads as a size of -1, and the reader decodes by
        /// counting down from the size, so it would hand back nothing for that
        /// file. Such a set is read through views of its volumes whose headers
        /// say "the largest size" instead (<see cref="PatchedVolumeStream"/>), with
        /// which the reader decodes up to the end of the data; the volumes on disk
        /// are not touched.
        /// </summary>
        public static OpenedArchive OpenForExtraction(List<string> volumes, string subject, int openVolumeLimit)
        {
            var opened = Open(volumes, openVolumeLimit);
            bool needsPatchedHeaders;

            try
            {
                var archive = opened.Archive;

                needsPatchedHeaders = archive.Type == ArchiveType.Rar && archive.Entries.Any(e => !e.IsDirectory && e.Size < 0);
            }
            catch (Exception)
            {
                opened.Dispose();

                throw;
            }

            if (!needsPatchedHeaders)
            {
                return opened;
            }

            opened.Dispose();

            var layout = RarVolumeWalker.Read(volumes);

            if (layout.Problem != null)
            {
                throw new GameArchiveExtractionException($"{subject} cannot be read: {layout.Problem}");
            }

            var streams = ArchiveVolumeStreams.Open(volumes, layout.Patches, new VolumeHandlePool(openVolumeLimit));

            try
            {
                // The reader leaves streams it was handed open (ReaderOptions.ForExternalStream),
                // which is what is wanted: OpenedArchive closes them.
                return new OpenedArchive(RarArchive.OpenArchive(streams), streams);
            }
            catch (Exception)
            {
                ArchiveVolumeStreams.Dispose(streams);

                throw;
            }
        }

        /// <summary>
        /// A solid RAR keeps its decoder state from one entry to the next, so an
        /// entry that is left unread corrupts every entry after it. Entries we
        /// do not want must still be read through.
        /// </summary>
        public static bool MustReadSkippedEntries(IArchive archive)
        {
            return archive.Type == ArchiveType.Rar && archive.IsSolid;
        }

        public static void ReadAndDiscard(IArchiveEntry entry)
        {
            // The inspection refuses a solid set with a compressed entry of unrecorded
            // size, so one that gets here is stored, which leaves no decoder state
            // behind for the entries after it to depend on and so need not be read.
            if (ArchiveEntrySize.IsUnknown(entry))
            {
                return;
            }

            using (var stream = entry.OpenEntryStream())
            {
                stream.CopyTo(Stream.Null);
            }
        }

        public sealed class OpenedArchive : IDisposable
        {
            private readonly IReadOnlyList<Stream> _streams;

            public OpenedArchive(IArchive archive, IReadOnlyList<Stream> streams)
            {
                Archive = archive;
                _streams = streams;
            }

            public IArchive Archive { get; }

            public void Dispose()
            {
                try
                {
                    Archive.Dispose();
                }
                finally
                {
                    ArchiveVolumeStreams.Dispose(_streams);
                }
            }
        }
    }
}
