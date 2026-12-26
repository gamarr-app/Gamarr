using System.IO;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// Where an import lands, whether it is moved or copied. For a folder, the
    /// contents go into game.Path, or, when an import subfolder is set
    /// (update-alongside imports), into that subfolder of the game folder. A file
    /// is named by the naming format.
    /// </summary>
    internal static class GameImportDestination
    {
        public static string Resolve(IBuildFileNames buildFileNames, GameFile gameFile, LocalGame localGame, bool isFolderDestination)
        {
            if (isFolderDestination)
            {
                return localGame.ImportSubfolder.IsNotNullOrWhiteSpace()
                    ? Path.Combine(localGame.Game.Path, localGame.ImportSubfolder)
                    : localGame.Game.Path;
            }

            if (ConsolePackages.GetUnitDestination(localGame) is { } unitDestination)
            {
                return unitDestination;
            }

            if (localGame.SetRole != ImportSetRole.None)
            {
                // A part of a multi-file release keeps its own name: the naming
                // format renders every part the same, so formatting would make
                // each part replace the one before it.
                return Path.Combine(localGame.Game.Path, Path.GetFileName(localGame.Path));
            }

            var newFileName = BuildImportFileName(buildFileNames, gameFile, localGame);

            return buildFileNames.BuildFilePath(localGame.Game, newFileName, GetDestinationExtension(localGame));
        }

        // A release that imports alongside the base game (update, DLC) can have
        // its own file name format; anything else is named like the base game.
        private static string BuildImportFileName(IBuildFileNames buildFileNames, GameFile gameFile, LocalGame localGame)
        {
            if (localGame.ImportSubfolder.IsNotNullOrWhiteSpace())
            {
                return buildFileNames.BuildImportFileName(localGame.Game, gameFile, localGame, localGame.CustomFormats);
            }

            return buildFileNames.BuildFileName(localGame.Game, gameFile, null, localGame.CustomFormats);
        }

        /// <summary>
        /// The extension the destination must carry. For a single-entry
        /// archive-wrapped release that is the inner entry's — naming XCI bytes
        /// "...[Base].7z" would leave the game just as invisible to a library
        /// scanner, in a new and more confusing way. Whole-archive mode has no
        /// inner entry and never reaches here: its destination is a folder.
        /// </summary>
        private static string GetDestinationExtension(LocalGame localGame)
        {
            if (localGame.ArchiveInspection != null && !localGame.ArchiveInspection.ExtractWholeArchive)
            {
                return Path.GetExtension(localGame.ArchiveInspection.EntryName);
            }

            return Path.GetExtension(localGame.Path);
        }
    }
}
