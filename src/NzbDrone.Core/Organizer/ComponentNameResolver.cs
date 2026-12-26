using System.IO;
using System.Linq;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Organizer
{
    public interface IComponentNameResolver
    {
        ComponentNameContext Resolve(GameFile gameFile);
        ComponentNameContext Resolve(Game game, LocalGame localGame);
    }

    public class ComponentNameResolver : IComponentNameResolver
    {
        private readonly IGameComponentRepository _componentRepository;

        public ComponentNameResolver(IGameComponentRepository componentRepository)
        {
            _componentRepository = componentRepository;
        }

        // What a stored file is: its component link when it has one, else the
        // unit folder it sits in (the same rule the component service uses to
        // link it in the first place).
        public ComponentNameContext Resolve(GameFile gameFile)
        {
            if (gameFile == null)
            {
                return null;
            }

            GameComponent component = null;

            if (gameFile.ComponentId > 0)
            {
                component = _componentRepository.Find(gameFile.ComponentId);
            }

            var relativePath = gameFile.RelativePath?.Replace('\\', '/');

            if (component?.ComponentType == GameComponentType.Update ||
                (component == null && GameFileUnit.IsUpdate(gameFile)))
            {
                var version = gameFile.GameVersion?.HasValue == true
                    ? gameFile.GameVersion
                    : GameVersion.Parse(component?.Key ?? GameFileUnit.GetUnitName(relativePath, GameFileUnit.UpdatesFolder));

                return ComponentNameContext.ForUpdate(version);
            }

            if (component?.ComponentType == GameComponentType.Dlc)
            {
                // A DLC the library only knows from the file (no metadata slot) is
                // titled by its name on disk, extension and all.
                var title = component.Key?.StartsWith("import:") == true && component.Title == Path.GetFileName(relativePath ?? string.Empty)
                    ? Path.GetFileNameWithoutExtension(component.Title)
                    : component.Title;

                return ComponentNameContext.ForDlc(title);
            }

            if (component == null && GameFileUnit.IsDlc(gameFile))
            {
                return ComponentNameContext.ForDlc(Path.GetFileNameWithoutExtension(GameFileUnit.GetUnitName(relativePath, GameFileUnit.DlcFolder)));
            }

            return null;
        }

        // A release being imported has no component yet. Its content type says
        // what it will be, and a DLC takes the title of the metadata slot the
        // component service will link it to, so the name chosen now is the one
        // a later rename keeps.
        public ComponentNameContext Resolve(Game game, LocalGame localGame)
        {
            if (localGame == null || !localGame.IsComponentRelease)
            {
                return null;
            }

            if (!localGame.ContentType.OccupiesDlcSlot())
            {
                return ComponentNameContext.ForUpdate(localGame.GameVersion);
            }

            var releaseName = Path.GetFileNameWithoutExtension(localGame.Path?.TrimEnd('/', '\\') ?? string.Empty);
            var slot = game?.Id > 0
                ? _componentRepository.GetByGame(game.Id)?
                    .Where(c => c.ComponentType == GameComponentType.Dlc)
                    .FirstOrDefault(c => GameComponentMatcher.ReleaseMatchesDlcTitle(releaseName, c.Title, game.Title))
                : null;

            return ComponentNameContext.ForDlc(slot?.Title ?? releaseName);
        }
    }
}
