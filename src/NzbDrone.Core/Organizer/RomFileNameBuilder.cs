using System;
using System.IO;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.RomCatalog;

namespace NzbDrone.Core.Organizer
{
    public interface IRomFileNameBuilder
    {
        // Null when the file is not a dump with a name of its own to keep; the
        // naming formats apply to it then.
        string BuildFileName(Game game, GameFile gameFile, RenameProfile renameProfile);
    }

    public class RomFileNameBuilder : IRomFileNameBuilder
    {
        private readonly IGameComponentRepository _componentRepository;
        private readonly INoIntroCatalogEntryRepository _noIntroEntryRepository;

        public RomFileNameBuilder(IGameComponentRepository componentRepository,
                                  INoIntroCatalogEntryRepository noIntroEntryRepository)
        {
            _componentRepository = componentRepository;
            _noIntroEntryRepository = noIntroEntryRepository;
        }

        public string BuildFileName(Game game, GameFile gameFile, RenameProfile renameProfile)
        {
            if (renameProfile == RenameProfile.SwitchOwnfoil)
            {
                var switchFileName = GetSwitchOwnfoilFileName(game, gameFile);

                if (switchFileName.IsNotNullOrWhiteSpace())
                {
                    return switchFileName;
                }
            }

            return GetNoIntroFileName(gameFile, renameProfile);
        }

        // The Switch layout is built from the name the dumper wrote, since the title
        // id, the nsp version and the region only ever exist there - nothing in the
        // metadata carries them. Names are tried in order of how close they are to
        // the dump itself, and the first one carrying a title id wins.
        private string GetSwitchOwnfoilFileName(Game game, GameFile gameFile)
        {
            if (gameFile == null)
            {
                return null;
            }

            var candidates = new[]
            {
                gameFile.OriginalFilePath,
                gameFile.SceneName,
                gameFile.RelativePath,
                gameFile.Path
            };

            foreach (var candidate in candidates)
            {
                if (candidate.IsNullOrWhiteSpace())
                {
                    continue;
                }

                var sourceName = Path.GetFileName(candidate.Replace('\\', '/'));
                var fileName = SwitchOwnfoilNameBuilder.BuildFileName(sourceName, game?.Title, gameFile.GameVersion);

                if (fileName.IsNotNullOrWhiteSpace())
                {
                    return fileName;
                }
            }

            return null;
        }

        private string GetNoIntroFileName(GameFile gameFile, RenameProfile renameProfile)
        {
            if (gameFile == null)
            {
                return null;
            }

            var actualFileName = GetActualFileName(gameFile);
            var catalogEntry = ResolveNoIntroCatalogEntry(gameFile, actualFileName);

            if (catalogEntry == null)
            {
                return null;
            }

            // Only the No-Intro profiles rename to a No-Intro catalog name. Under any
            // other profile a catalogued file keeps the name it already has.
            if (renameProfile is RenameProfile.Gamarr or RenameProfile.SwitchOwnfoil)
            {
                return Path.GetFileNameWithoutExtension(actualFileName);
            }

            var expectedFileName = NoIntroRenameProfileEvaluator.GetExpectedFileName(catalogEntry, actualFileName, renameProfile);
            return Path.GetFileNameWithoutExtension(expectedFileName);
        }

        private NoIntroCatalogEntry ResolveNoIntroCatalogEntry(GameFile gameFile, string actualFileName)
        {
            if (actualFileName.IsNullOrWhiteSpace())
            {
                return null;
            }

            if (gameFile.ComponentId > 0)
            {
                var component = _componentRepository.Get(gameFile.ComponentId);

                if (component != null)
                {
                    return FindMatchingCatalogEntry(component, actualFileName);
                }
            }

            if (gameFile.GameId <= 0)
            {
                return null;
            }

            return _componentRepository.GetByGame(gameFile.GameId)
                .Where(NoIntroComponentMatcher.IsNoIntroComponent)
                .Select(component => FindMatchingCatalogEntry(component, actualFileName))
                .FirstOrDefault(entry => entry != null);
        }

        private NoIntroCatalogEntry FindMatchingCatalogEntry(GameComponent component, string actualFileName)
        {
            if (component == null)
            {
                return null;
            }

            return _noIntroEntryRepository.All()
                .Where(entry => NoIntroComponentMatcher.IsComponentMatch(component, entry) && EntryMatchesActualFileName(entry, actualFileName))
                .OrderBy(entry => entry.SystemKey)
                .ThenBy(entry => entry.CanonicalName)
                .FirstOrDefault();
        }

        private static bool EntryMatchesActualFileName(NoIntroCatalogEntry entry, string actualFileName)
        {
            if (entry == null || actualFileName.IsNullOrWhiteSpace())
            {
                return false;
            }

            return string.Equals(entry.CanonicalFileName, actualFileName, StringComparison.Ordinal) ||
                string.Equals(entry.NumberedCanonicalFileName, actualFileName, StringComparison.Ordinal);
        }

        private static string GetActualFileName(GameFile gameFile)
        {
            if (gameFile.OriginalFilePath.IsNotNullOrWhiteSpace())
            {
                return Path.GetFileName(gameFile.OriginalFilePath);
            }

            if (gameFile.RelativePath.IsNotNullOrWhiteSpace())
            {
                return Path.GetFileName(gameFile.RelativePath);
            }

            return Path.GetFileName(gameFile.Path);
        }
    }
}
