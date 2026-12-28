using NLog;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// The imports that take no existing file's place, so nothing is recycled
    /// for them.
    /// </summary>
    internal static class AlongsideImport
    {
        /// <summary>
        /// False when the import replaces the base game, which is the caller's
        /// job; otherwise it is imported and <paramref name="moveFileResult"/>
        /// filled in.
        /// </summary>
        public static bool TryImport(IMoveGameFiles gameFileMover, GameFile gameFile, LocalGame localGame, bool copyOnly, GameFileMoveResult moveFileResult, Logger logger)
        {
            // Releases that require the base game (updates, DLC, season passes)
            // import ALONGSIDE the existing game instead of replacing it
            // (gamarr-app/Gamarr#149 phase 0): the base stays, and the release
            // lands in a typed subfolder with its own record.
            var contentType = localGame.ContentType;

            // A component never takes the base's place, whether or not a base is
            // recorded: with none, it still lands in its own subfolder instead of
            // masquerading as the base game.
            if (localGame.IsComponentRelease)
            {
                localGame.ImportSubfolder = ComponentSlot.GetImportSubfolder(localGame);

                logger.Debug("Importing {0} release alongside existing game into {1}", contentType, localGame.ImportSubfolder);

                moveFileResult.GameFile = copyOnly
                    ? gameFileMover.CopyGameFile(gameFile, localGame)
                    : gameFileMover.MoveGameFile(gameFile, localGame);

                localGame.OldFiles = moveFileResult.OldFiles;

                return true;
            }

            // A further file of a multi-file release is a part of the base the lead
            // file just replaced, not a replacement for it: recycling the existing
            // base here would delete the lead (and every part before this one).
            if (localGame.SetRole == ImportSetRole.Member)
            {
                logger.Debug("Importing {0} as a further part of the release alongside the files already imported", localGame.Path);

                localGame.OldFiles = moveFileResult.OldFiles;

                moveFileResult.GameFile = copyOnly
                    ? gameFileMover.CopyGameFile(gameFile, localGame)
                    : gameFileMover.MoveGameFile(gameFile, localGame);

                return true;
            }

            return false;
        }
    }
}
