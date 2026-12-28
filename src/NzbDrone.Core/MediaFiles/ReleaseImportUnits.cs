using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archives;

namespace NzbDrone.Core.MediaFiles
{
    internal static class ReleaseImportUnits
    {
        /// <summary>
        /// What a release folder is imported as. For games the folder is normally
        /// one unit, the folder path standing for the game, and that stays so for
        /// PC releases (an installer tree, archives included, is the game).
        ///
        /// A console plays no archive, and a console release folder holding
        /// archives (a BlueRoms torrent is .7z files next to a
        /// .pad filler folder, an html page, metadata.json and imgs/) is a
        /// wrapper around game files. Imported whole, the .7z files and that
        /// litter would land in the game folder. So it is imported the way a
        /// folder of loose files is: each game file and each archive on its own,
        /// archives are extracted by the decision peek and the mover, and
        /// everything else stays in the download folder.
        ///
        /// A PlayStation package release holding DLC, updates or backports is
        /// split the same way, one unit per package (<see cref="ConsolePackages"/>).
        ///
        /// Any other console folder with no archive keeps being one unit:
        /// folder-shaped console releases (a disc dump with its sidecars) are not
        /// touched.
        /// </summary>
        public static List<string> Get(IDiskScanService diskScanService, string folderPath, Game game, Logger logger)
        {
            if (!ArchiveImportRules.ArchivesAreGameContent(game))
            {
                // The first volume of a multi-volume set stands for the set, the
                // other volumes are not units. Hidden folders and extras are the
                // scan's own litter filter, and a proof or sample archive is never
                // the game.
                var files = diskScanService.FilterPaths(folderPath, diskScanService.GetVideoFiles(folderPath));
                var packageUnits = ConsolePackages.GetUnits(game, folderPath, files);

                if (packageUnits != null)
                {
                    logger.Debug("Importing the packages of release folder {0} one by one: {1}", folderPath, string.Join(", ", packageUnits.Select(Path.GetFileName)));

                    return packageUnits;
                }

                var units = files
                    .Where(f => !GameArchiveFiles.IsInReleaseExtraFolder(folderPath, f))
                    .ToList();

                if (units.Any(GameArchiveFiles.IsArchiveFile))
                {
                    logger.Debug("Importing the game files and archives of release folder {0} one by one: {1}", folderPath, string.Join(", ", units.Select(Path.GetFileName)));

                    return units;
                }
            }

            logger.Debug("Importing game folder: {0}", folderPath);

            return new List<string> { folderPath };
        }
    }
}
