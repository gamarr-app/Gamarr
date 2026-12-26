using System.Collections.Generic;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.MetadataSource;

namespace NzbDrone.Core.Games
{
    public interface IGameSourceLookup
    {
        GameMetadata FindForAdd(Game newGame);
        GameMetadata FindForRefresh(Game game, GameMetadata current);
    }

    /// <summary>
    /// Which metadata source answers for a game: IGDB for one it knows, Steam
    /// or RAWG for one it does not.
    /// </summary>
    public class GameSourceLookup : IGameSourceLookup
    {
        private readonly IProvideGameInfo _gameInfo;
        private readonly Logger _logger;

        public GameSourceLookup(IProvideGameInfo gameInfo, Logger logger)
        {
            _gameInfo = gameInfo;
            _logger = logger;
        }

        public GameMetadata FindForAdd(Game newGame)
        {
            // Get steamAppId from either the game directly or from its metadata
            var steamAppId = newGame.SteamAppId > 0 ? newGame.SteamAppId : newGame.GameMetadata?.Value?.SteamAppId ?? 0;

            // If we have a SteamAppId but no IgdbId, fetch full metadata from Steam
            if (newGame.IgdbId <= 0 && steamAppId > 0)
            {
                _logger.Debug("Adding Steam game without IGDB ID. SteamAppId: {0}", steamAppId);
                var metadata = _gameInfo.GetGameBySteamAppId(steamAppId);

                if (metadata == null)
                {
                    throw new ValidationException(new List<ValidationFailure>
                    {
                        new ValidationFailure("SteamAppId", $"A game with Steam App ID {steamAppId} was not found.", steamAppId)
                    });
                }

                EnsureNotDlc(metadata);

                return metadata;
            }

            // A game found only on RAWG (no Steam page, not on IGDB or IGDB
            // isn't configured) has neither id; asking IGDB for id 0 would
            // always answer "not found".
            var rawgId = newGame.GameMetadata?.Value?.RawgId ?? 0;

            if (GameIdentity.IsRawgOnly(newGame.IgdbId, steamAppId, rawgId))
            {
                _logger.Debug("Adding RAWG-only game. RawgId: {0}", rawgId);
                var rawgMetadata = _gameInfo.GetGameInfoByRawgId(rawgId);

                if (rawgMetadata == null)
                {
                    throw new ValidationException(new List<ValidationFailure>
                    {
                        new ValidationFailure("RawgId", $"A game with RAWG ID {rawgId} was not found. Check that the RAWG API key is set in Settings -> General and that RAWG is reachable.", rawgId)
                    });
                }

                EnsureNotDlc(rawgMetadata);

                return rawgMetadata;
            }

            GameMetadata igdbMetadata;

            try
            {
                igdbMetadata = _gameInfo.GetGameInfoByIgdbId(newGame.IgdbId);
            }
            catch (GameNotFoundException)
            {
                igdbMetadata = null;
            }

            // The aggregate proxy returns null (rather than throwing) when the
            // game wasn't found or IGDB credentials are unset; wrapping null in
            // the lazy metadata crashed later with an NRE instead of a
            // validation error (and killed whole import-list sync batches).
            if (igdbMetadata == null)
            {
                _logger.Error("IgdbId {0} was not found, it may have been removed from IGDB. Path: {1}", newGame.IgdbId, newGame.Path);

                throw new ValidationException(new List<ValidationFailure>
                                              {
                                                  new ValidationFailure("IgdbId", $"A game with this ID was not found. Path: {newGame.Path}", newGame.IgdbId)
                                              });
            }

            EnsureNotDlc(igdbMetadata);

            return igdbMetadata;
        }

        // Null when no source answered; the game is then left as it is.
        public GameMetadata FindForRefresh(Game game, GameMetadata current)
        {
            GameMetadata gameInfo;

            if (GameIdentity.IsRawgOnly(current))
            {
                // A game found only on RAWG (no Steam or IGDB id)
                // refreshes through RAWG; asking IGDB for id 0 can only
                // come back empty. The aggregate proxy answers null,
                // never "not found", when the key was removed or RAWG is
                // down, so the game is left alone (not marked deleted)
                // until RAWG answers again.
                gameInfo = _gameInfo.GetGameInfoByRawgId(current.RawgId);

                if (gameInfo == null)
                {
                    _logger.Warn("Could not refresh RAWG game {0} (RawgId: {1}); RAWG returned nothing", game.Title, current.RawgId);
                    return null;
                }
            }
            else if (game.IgdbId <= 0 && current.SteamAppId > 0)
            {
                // Use SteamAppId if IgdbId is not available (Steam-only games)
                gameInfo = _gameInfo.GetGameInfoBySteamAppId(current.SteamAppId);

                if (gameInfo == null)
                {
                    _logger.Warn("Could not refresh Steam game {0} (SteamAppId: {1})", game.Title, current.SteamAppId);
                    return null;
                }
            }
            else
            {
                gameInfo = _gameInfo.GetGameInfoByIgdbId(game.IgdbId);

                // The aggregate proxy returns null (rather than throwing)
                // when every source failed or IGDB credentials are unset;
                // dereferencing it crashed the whole refresh command.
                if (gameInfo == null)
                {
                    _logger.Warn("Could not refresh game info for {0} (IGDB: {1}); metadata sources returned nothing", game.Title, game.IgdbId);
                    return null;
                }
            }

            return gameInfo;
        }

        // DLC belongs under its base game as a component slot, not as a
        // standalone library entry (#149). Blocking here covers interactive
        // adds, Discover, and import-list syncs (which skip failures), so a
        // Steam library list no longer floods the library with DLC entries.
        private static void EnsureNotDlc(GameMetadata metadata)
        {
            if (metadata.GameType != GameType.DlcAddon)
            {
                return;
            }

            throw new ValidationException(new List<ValidationFailure>
            {
                new ValidationFailure("GameType", $"'{metadata.Title}' is DLC, not a standalone game. Add the base game instead and monitor this DLC in its Components panel.", metadata.Title)
            });
        }
    }
}
