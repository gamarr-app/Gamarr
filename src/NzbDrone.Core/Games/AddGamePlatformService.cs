using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Games
{
    public interface IAddGamePlatformService
    {
        void ApplyMetadataPlatform(Game game);
        void ApplyDefaultRootFolder(Game newGame);
        void LogPathMismatch(Game game);
    }

    public class AddGamePlatformService : IAddGamePlatformService
    {
        private readonly IPlatformRootFolderService _platformRootFolderService;
        private readonly Logger _logger;

        public AddGamePlatformService(IPlatformRootFolderService platformRootFolderService, Logger logger)
        {
            _platformRootFolderService = platformRootFolderService;
            _logger = logger;
        }

        // A library entry's Platform decides which releases it accepts
        // (PlatformSpecification tier 1), but nothing ever derived it from the
        // metadata we just fetched, so every add landed on Unknown even for a
        // console exclusive. Only fill it in when the metadata is unambiguous;
        // an explicit choice from the caller always wins.
        public void ApplyMetadataPlatform(Game game)
        {
            if (game.Platform != PlatformFamily.Unknown)
            {
                return;
            }

            // A path that already sits under a platform root folder says which
            // platform the files are for, and outranks the metadata: a
            // multi-platform title imported from the Switch folder is the
            // Switch copy even though IGDB lists it everywhere. Without this
            // two imports of one title (a PC and a Switch folder) were both
            // platform-agnostic adds and the second collided with the first.
            var pathFamily = _platformRootFolderService.GetPlatformForPath(game.Path);

            if (pathFamily != PlatformFamily.Unknown)
            {
                _logger.Debug("Platform for '{0}' resolved to {1} from path {2}", game.GameMetadata?.Value?.Title, pathFamily, game.Path);
                game.Platform = pathFamily;

                return;
            }

            var family = GamePlatform.UnambiguousFamily(game.GameMetadata?.Value?.Platforms);

            if (family != PlatformFamily.Unknown)
            {
                _logger.Debug("Platform for '{0}' resolved to {1} from metadata", game.GameMetadata.Value.Title, family);
                game.Platform = family;
            }
        }

        // The root folder stays a per-entry choice made at add time; this only
        // supplies the default when the caller didn't pick one (API clients and
        // import-list syncs; the UI pre-fills the same value in the add dialog).
        // Platform has already been resolved from metadata by this point, so a
        // Switch exclusive lands in the Switch folder rather than the global one.
        public void ApplyDefaultRootFolder(Game newGame)
        {
            if (newGame.RootFolderPath.IsNotNullOrWhiteSpace())
            {
                return;
            }

            var defaultRootFolderPath = _platformRootFolderService.GetDefaultRootFolderPath(newGame.Platform);

            if (defaultRootFolderPath.IsNullOrWhiteSpace())
            {
                return;
            }

            _logger.Debug("Using default root folder [{0}] for platform {1}", defaultRootFolderPath, newGame.Platform);

            newGame.RootFolderPath = defaultRootFolderPath;
        }

        // An explicit platform outranks the one the path implies (an API client
        // may mean exactly that), so a platform that disagrees with the root
        // folder it was added under is worth a line: from the outside it reads
        // as the platform choice being ignored (#311).
        public void LogPathMismatch(Game game)
        {
            if (game.Platform == PlatformFamily.Unknown)
            {
                return;
            }

            var pathFamily = _platformRootFolderService.GetPlatformForPath(game.Path);

            // A PlayStation folder holding a PS5 game is not a disagreement
            if (pathFamily != PlatformFamily.Unknown && !GamePlatform.IsSameLibraryPlatform(game.Platform, pathFamily))
            {
                _logger.Info("{0} is added as platform {1}, although {2} is under the {3} platform root folder", game, game.Platform, game.Path, pathFamily);
            }
        }
    }
}
