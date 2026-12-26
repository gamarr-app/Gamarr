using System;
using System.Linq;
using System.Net;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// What deleting one game file means for the game's update and DLC files.
    /// </summary>
    internal static class ComponentDeletion
    {
        /// <summary>
        /// Refuses to delete the base record while update/DLC folders live inside
        /// the game folder.
        /// </summary>
        /// <remarks>
        /// The base record's path IS the game folder, so recycling it took every
        /// component's Updates/ and DLC/ subfolder with it — records the user
        /// never asked to delete (gamarr-app/Gamarr#215). Nothing on disk says
        /// which loose files belong to the base rather than to a component, so
        /// refusing is the only answer that cannot destroy data; deleting the
        /// components first, or deleting the whole game, both still work.
        /// </remarks>
        public static void EnsureNoComponentsInside(Game game, GameFile gameFile, IMediaFileService mediaFileService, Logger logger)
        {
            var components = mediaFileService.GetFilesByGame(game.Id)
                                             .Where(f => f.Id != gameFile.Id && f.IsSubfolderUnit(game))
                                             .ToList();

            if (components.Empty())
            {
                return;
            }

            var names = string.Join(", ", components.Select(f => f.RelativePath).Take(5));

            logger.Warn("Not deleting game folder ({0}): {1} update/DLC file(s) are stored inside it ({2}).", game.Path, components.Count, names);

            throw new NzbDroneClientException(HttpStatusCode.Conflict,
                "Game folder ({0}) also holds {1} update/DLC file(s) ({2}). Delete those first, or delete the game with its files.",
                game.Path,
                components.Count,
                names);
        }

        /// <summary>
        /// Drops the component slot of a deleted update or imported DLC folder.
        /// </summary>
        /// <remarks>
        /// Update slots are keyed by the version folder and imported DLC slots by
        /// the release folder, so once the folder is gone the slot describes
        /// nothing — and being monitored it would be searched for and grabbed
        /// again. Metadata DLC slots (igdb:/steam:) are kept: they are the
        /// catalogue entry, which correctly goes back to wanted. Mirrors
        /// UpdateRetentionService.
        /// </remarks>
        public static void CleanupComponentSlot(Game game, GameFile gameFile, IGameComponentRepository componentRepository, IMediaFileService mediaFileService, Logger logger)
        {
            if (gameFile.ComponentId <= 0 || !gameFile.IsSubfolderUnit(game))
            {
                return;
            }

            var slot = componentRepository.GetByGame(game.Id)
                                          .FirstOrDefault(c => c.Id == gameFile.ComponentId);

            if (slot == null)
            {
                return;
            }

            var fileDerived = slot.ComponentType == GameComponentType.Update ||
                              (slot.ComponentType == GameComponentType.Dlc && slot.Key.StartsWith("import:", StringComparison.OrdinalIgnoreCase));

            if (!fileDerived)
            {
                return;
            }

            if (mediaFileService.GetFilesByGame(game.Id).Any(f => f.ComponentId == slot.Id))
            {
                return;
            }

            logger.Debug("Removing component slot '{0}' left behind by the deleted {1}", slot.Title, gameFile.RelativePath);
            componentRepository.Delete(slot.Id);
        }
    }
}
