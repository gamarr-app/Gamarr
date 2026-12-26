using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    /// <summary>
    /// The files of a release have to be the entry's platform's kind of file.
    /// PlatformMismatchSpecification judges what the release's name says; this
    /// judges what is on disk, because a release folder is imported verbatim and
    /// its name can say nothing at all ("Unrailed-RUNE", a PC scene release,
    /// went into a Switch entry as rune-unrailed.iso).
    ///
    /// It only has an opinion where the platform has a file format of its own
    /// (<see cref="PlatformParser.HasConsoleExtensions"/>: Switch is nsp, nsz,
    /// xci, xcz) and the release holds none of it but does hold a PC payload (an
    /// iso, an installer). A release with a console file next to a stray
    /// installer is still a console release. Entries without a platform, PC
    /// entries and platforms with no format of their own (a PlayStation disc is
    /// an iso too) are never judged here.
    ///
    /// An archive has already been looked into by the time this runs
    /// (ImportDecisionMaker.InspectArchive). One that is extracted whole (Wii U
    /// has both a format of its own and folder releases) is judged by the files
    /// inside it, like a folder. A single extracted ROM is fine as it is, and
    /// one that cannot be looked into is NotArchiveSpecification's to reject.
    /// </summary>
    public class PlatformFilesSpecification : IImportDecisionEngineSpecification
    {
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public PlatformFilesSpecification(IDiskProvider diskProvider, Logger logger)
        {
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            var gamePlatform = localGame.Game?.Platform ?? PlatformFamily.Unknown;

            var inspection = localGame.ArchiveInspection;

            if (!PlatformParser.HasConsoleExtensions(gamePlatform) ||
                inspection is { ExtractWholeArchive: false } ||
                string.IsNullOrWhiteSpace(localGame.Path))
            {
                return ImportSpecDecision.Accept();
            }

            // A release folder is the import unit for most games, a loose file
            // the exception.
            var files = inspection?.EntryNames ??
                        (_diskProvider.FolderExists(localGame.Path)
                            ? (_diskProvider.GetFiles(localGame.Path, true) ?? Enumerable.Empty<string>()).ToList()
                            : new List<string> { localGame.Path });

            if (files.Any(f => PlatformParser.ParseFileExtensionPlatform(f) != PlatformFamily.Unknown))
            {
                return ImportSpecDecision.Accept();
            }

            var pcExtensions = ExecutablePayloads.PcPayloadExtensions;
            var pcFile = files.FirstOrDefault(f => pcExtensions.Contains(Path.GetExtension(f)));

            if (pcFile == null)
            {
                return ImportSpecDecision.Accept();
            }

            var extension = Path.GetExtension(pcFile);

            _logger.Debug("{0} holds {1} and no {2} file, it is a PC release", localGame.Path, pcFile, gamePlatform);

            return ImportSpecDecision.Reject(
                ImportRejectionReason.PlatformFiles,
                "Release contains PC files ('{0}'), not {1}",
                extension,
                gamePlatform);
        }
    }
}
