using NzbDrone.Core.Games;

namespace Gamarr.Api.V3.Games
{
    internal static class LookupPlatform
    {
        /// <summary>
        /// Show the platform the add path would derive for a game that isn't in
        /// the library yet, so a lookup reports what adding it will store
        /// instead of a flat 'unknown'. Applies to every lookup form (term,
        /// igdb:, steam:, /igdb, /steam, /rawg) — the two forms only ever
        /// differed because an already-added game came back as its library row,
        /// carrying the platform stored on it.
        ///
        /// Library rows (Id > 0) are left alone: their Platform is user state,
        /// and the UI round-trips this resource back on edit, so overwriting a
        /// deliberate "any" (Unknown) here would silently pin the entry.
        /// </summary>
        public static Game Derive(Game game)
        {
            if (game == null || game.Id > 0 || game.Platform != PlatformFamily.Unknown)
            {
                return game;
            }

            game.Platform = GamePlatform.UnambiguousFamily(game.GameMetadata?.Value?.Platforms);

            return game;
        }
    }
}
