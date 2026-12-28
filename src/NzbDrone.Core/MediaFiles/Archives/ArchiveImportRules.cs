using NLog;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.Archives
{
    /// <summary>
    /// What an import does about archives. It depends on the game's platform,
    /// which <see cref="IGameArchiveService"/> does not see.
    /// </summary>
    public static class ArchiveImportRules
    {
        /// <summary>
        /// Phase one of archive-wrapped import: a cheap header-only peek. When the
        /// release is nothing but an archive around a single game file, Path is
        /// pointed at the archive — which makes the import unit one file instead of
        /// an opaque folder, so release junk (filler .pad dirs, html, metadata) is
        /// left behind — and Size is replaced with the uncompressed entry size.
        ///
        /// It has to happen here rather than in a spec: specs can only accept or
        /// reject, and FreeSpaceSpecification, the custom format calculator and the
        /// file namer all need the corrected size and extension before they run.
        /// Nothing is decompressed; extraction happens in the mover, on approval.
        /// </summary>
        public static void Inspect(IGameArchiveService archiveService, LocalGame localGame, Logger logger)
        {
            var allowWholeArchive = AllowsWholeArchiveExtraction(localGame.Game);

            GameArchiveInspection inspection;

            try
            {
                inspection = archiveService.InspectImportUnit(localGame.Path, allowWholeArchive);
            }
            catch (GameArchiveExtractionException ex)
            {
                // The release is an archive that cannot be imported. Importing
                // what is left of it would put fragments in the library, so say
                // which file and why, and let NotArchiveSpecification reject it.
                logger.Warn(ex, "Unable to import archive release {0}: {1}", localGame.Path, ex.Message);

                localGame.ArchiveProblem = ex.Message;

                return;
            }

            if (inspection == null)
            {
                return;
            }

            if (inspection.ExtractWholeArchive)
            {
                logger.Debug("Import unit {0} is an archive with no single extractable game file; extracting all of it ({1} bytes) into the game folder",
                    localGame.Path,
                    inspection.EntrySize);
            }
            else
            {
                logger.Debug("Import unit {0} is an archive-wrapped release; importing {1} ({2} bytes) instead",
                    localGame.Path,
                    inspection.EntryName,
                    inspection.EntrySize);
            }

            localGame.ArchiveInspection = inspection;
            localGame.Path = inspection.ArchivePath;
            localGame.Size = inspection.EntrySize;

            if (inspection.ExtractWholeArchive && ConsolePackages.AppliesTo(localGame.Game))
            {
                inspection.Packages = PackageArchiveSplit.FindPackages(inspection);
            }
        }

        /// <summary>
        /// Upgrading recycles the file the game has now before the new one is
        /// moved in, and with the recycle bin off that is deletion. So first
        /// make sure what comes in is playable. NotArchiveSpecification rejects
        /// a loose archive and the folder import splits a console release into
        /// extractable units, so this is the backstop that stands between
        /// anything they miss (a release folder that still carries its .7z
        /// files) and the only working copy.
        /// </summary>
        public static void EnsurePlayable(IGameArchiveService archiveService, LocalGame localGame, Logger logger)
        {
            var unplayableReason = archiveService.FindUnplayableImportReason(localGame);

            if (unplayableReason != null)
            {
                logger.Warn("Not importing {0} for {1}, the existing game file is left alone: {2}", localGame.Path, localGame.Game, unplayableReason);

                throw new UnplayableImportException(unplayableReason);
            }
        }

        /// <summary>
        /// Whether an archive holding no single extractable ROM entry may be
        /// extracted wholesale into the game folder.
        ///
        /// A release for a platform whose games are sets of files
        /// (<see cref="GamePlatform.ShipsAsFileSet"/>) cannot be represented by a
        /// single-file extract, so the whole tree is the right unit. A cartridge
        /// platform keeps the exactly-one-ROM-entry rule, where collapsing a
        /// release into one file is both possible and what the library scanner
        /// wants.
        /// </summary>
        public static bool AllowsWholeArchiveExtraction(Game game)
        {
            return game == null || GamePlatform.ShipsAsFileSet(game.Platform);
        }

        /// <summary>
        /// Whether archives inside a release folder are part of the game, so the
        /// folder is imported as one unit, archives and all. True of PC only: an
        /// installer tree keeps its archives, while a console plays no .rar, so a
        /// console folder holding one must have it extracted or be refused.
        /// </summary>
        public static bool ArchivesAreGameContent(Game game)
        {
            return game == null || game.IsPcEntry();
        }
    }
}
