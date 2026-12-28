using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;

namespace Gamarr.Api.V3.GameFiles
{
    // Which slot of its game a file fills, for GameFileResource
    internal static class GameFileComponents
    {
        public static GameFileResource ToResource(this GameFile model, Game game, IUpgradableSpecification upgradableSpecification, ICustomFormatCalculationService formatCalculationService, List<GameComponent> components)
        {
            var component = components.FirstOrDefault(x => x.Id == model.ComponentId);

            return model.ToResource(game, upgradableSpecification, formatCalculationService, component);
        }

        public static string TypeName(GameFile model, Game game, GameComponent component)
        {
            if (component != null)
            {
                return component.ComponentType switch
                {
                    GameComponentType.Base => "base",
                    GameComponentType.Update => "update",
                    GameComponentType.Dlc => "dlc",
                    GameComponentType.NoIntroRetailRom => "noIntroRetailRom",
                    GameComponentType.NoIntroMultiboot => "noIntroMultiboot",
                    GameComponentType.NoIntroVideo => "noIntroVideo",
                    GameComponentType.NoIntroBios => "noIntroBios",
                    GameComponentType.NoIntroRomhackOrUnverified => "noIntroRomhackOrUnverified",
                    _ => "file"
                };
            }

            // The game folder itself IS the file: that is the base game,
            // whether the record names the folder or (older rows) stores an
            // empty string.
            if (model.IsFolder(game))
            {
                return "base";
            }

            if (GameFileUnit.IsUpdate(model))
            {
                return "update";
            }

            if (GameFileUnit.IsDlc(model))
            {
                return "dlc";
            }

            return "file";
        }
    }
}
