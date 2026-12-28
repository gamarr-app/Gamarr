using FluentValidation;
using NzbDrone.Core.Games;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Validation.Paths;
using Gamarr.Http.REST;

namespace Gamarr.Api.V3.Games
{
    // The rules of GameController for one library entry per title and platform (#150)
    internal static class GameIdentityRules
    {
        public static void KeepOneEntryPerPlatform(this ResourceValidator<GameResource> putValidator, IGameService gamesService, GameDuplicateValidator gameDuplicateValidator)
        {
            // Re-platforming an entry onto a sibling's platform would make the
            // pair a same-platform duplicate. Only checked when the platform
            // actually changes, so a legacy Unknown + platformed pair can
            // still be edited.
            putValidator.RuleFor(s => s.Platform)
                .Must((resource, platform) =>
                {
                    var stored = gamesService.GetGame(resource.Id);

                    if (stored == null || stored.Platform == platform)
                    {
                        return true;
                    }

                    var probe = new Game { Id = stored.Id, Platform = platform, GameMetadata = stored.GameMetadata };

                    return gameDuplicateValidator.FindDuplicate(probe) == null;
                })
                .WithMessage("This title is already in the library for that platform");
        }

        public static void RequireNewExternalId(this ResourceValidator<GameResource> postValidator, GameExistsValidator gamesExistsValidator, IPlatformRootFolderService platformRootFolderService)
        {
            // The platform the add will end up with for the duplicate check:
            // the one supplied, else the platform root folder the supplied
            // path sits under. AddGameService applies the same rule, so a
            // POST /game with only a path collides per platform exactly like
            // /game/import does, instead of as a platform-agnostic add.
            PlatformFamily EffectivePlatform(GameResource s) =>
                s.Platform != PlatformFamily.Unknown
                    ? s.Platform
                    : platformRootFolderService.GetPlatformForPath(s.Path);

            // Allow IgdbId, SteamAppId (for Steam-only games) or RawgId (for
            // games found only on RAWG). The exists check is platform-aware:
            // the same title may be added once per platform (#150).
            postValidator.RuleFor(s => s.IgdbId)
                .NotNull()
                .NotEmpty()
                .Must((resource, igdbId) => gamesExistsValidator.Validate(igdbId, EffectivePlatform(resource)))
                .WithMessage("Game already exists")
                .When(s => s.SteamAppId <= 0 && !GameIdentity.IsRawgOnly(s.IgdbId, s.SteamAppId, s.RawgId));
            postValidator.RuleFor(s => s.SteamAppId)
                .GreaterThan(0)
                .Must((resource, steamAppId) => gamesExistsValidator.ValidateSteamAppId(steamAppId, EffectivePlatform(resource)))
                .When(s => s.IgdbId <= 0 && !GameIdentity.IsRawgOnly(s.IgdbId, s.SteamAppId, s.RawgId))
                .WithMessage("Either IgdbId, SteamAppId or RawgId must be provided");
            postValidator.RuleFor(s => s.RawgId)
                .Must((resource, rawgId) => gamesExistsValidator.ValidateRawgId(rawgId, EffectivePlatform(resource)))
                .When(s => GameIdentity.IsRawgOnly(s.IgdbId, s.SteamAppId, s.RawgId))
                .WithMessage("Game already exists");
        }
    }
}
