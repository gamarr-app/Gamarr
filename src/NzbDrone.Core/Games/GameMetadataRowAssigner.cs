using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Games
{
    public interface IGameMetadataRowAssigner
    {
        void Assign(Game newGame);
        List<Game> Assign(List<Game> gamesToAdd, bool ignoreErrors);
    }

    /// <summary>
    /// Gives each new library entry its metadata row. Games.GameMetadataId is
    /// unique, so two entries for one title need two rows.
    /// </summary>
    public class GameMetadataRowAssigner : IGameMetadataRowAssigner
    {
        private readonly IGameService _gameService;
        private readonly IGameMetadataService _gameMetadataService;
        private readonly Logger _logger;

        public GameMetadataRowAssigner(IGameService gameService,
                                       IGameMetadataService gameMetadataService,
                                       Logger logger)
        {
            _gameService = gameService;
            _gameMetadataService = gameMetadataService;
            _logger = logger;
        }

        // Same title in the same batch is only allowed once per platform. An
        // Unknown platform is platform-agnostic and conflicts with any other.
        public static void EnsureNotBatchDuplicate(Game game, List<Game> accepted)
        {
            var clash = accepted.Any(x => SameGame(x, game) &&
                                          (GameDuplicateValidator.PlatformsCollide(x.Platform, game.Platform) ||
                                           GameDuplicateValidator.PlatformsCollide(game.Platform, x.Platform)));

            if (clash)
            {
                throw new ValidationException(new List<ValidationFailure>
                {
                    new ValidationFailure("IgdbId", $"'{game.Title}' appears more than once in this request for platform {game.Platform}. Path: {game.Path}", game.IgdbId)
                });
            }
        }

        public void Assign(Game newGame)
        {
            _gameMetadataService.Upsert(newGame.GameMetadata.Value);

            // Platform-specific duplicate adds (#150): Games.GameMetadataId is
            // unique, so a second entry for the same title gets its own copy of
            // the metadata row (each entry refreshes its copy independently).
            if (newGame.Platform != PlatformFamily.Unknown &&
                _gameService.GetAllGames().Any(g => g.GameMetadataId == newGame.GameMetadata.Value.Id))
            {
                newGame.GameMetadata = CloneMetadata(newGame.GameMetadata.Value);
            }

            newGame.GameMetadataId = newGame.GameMetadata.Value.Id;
        }

        public List<Game> Assign(List<Game> gamesToAdd, bool ignoreErrors)
        {
            // UpsertMany matches rows by SteamAppId/IgdbId, so two entries for
            // the same title would share one metadata row, and
            // Games.GameMetadataId is unique. Only the first entry of each
            // title is upserted; later (different-platform) entries get a
            // cloned row, as in the single-add path.
            var clonedFrom = new Dictionary<Game, Game>();

            foreach (var game in gamesToAdd)
            {
                var first = gamesToAdd.First(x => ReferenceEquals(x, game) || SameGame(x, game));

                if (!ReferenceEquals(first, game))
                {
                    clonedFrom[game] = first;
                }
            }

            _gameMetadataService.UpsertMany(gamesToAdd.Where(x => !clonedFrom.ContainsKey(x)).Select(x => x.GameMetadata.Value).ToList());

            var usedMetadataIds = new HashSet<int>();
            var result = new List<Game>();

            foreach (var game in gamesToAdd)
            {
                if (clonedFrom.TryGetValue(game, out var source))
                {
                    game.GameMetadata = CloneMetadata(source.GameMetadata.Value);
                }
                else
                {
                    var metadataId = game.GameMetadata.Value.Id;

                    // The validator only checks paths, so an existing game on
                    // this metadata row (or an earlier entry in this batch)
                    // would hit the unique index on insert.
                    if (metadataId > 0 && (usedMetadataIds.Contains(metadataId) || _gameService.ExistsByMetadataId(metadataId)))
                    {
                        if (game.Platform == PlatformFamily.Unknown)
                        {
                            var failure = new ValidationException(new List<ValidationFailure>
                            {
                                new ValidationFailure("IgdbId", $"'{game.Title}' is already in the library.", game.IgdbId)
                            });

                            if (!ignoreErrors)
                            {
                                throw failure;
                            }

                            _logger.Debug("IgdbId {0} was not added, the game already exists. {1}", game.IgdbId, failure.Message);
                            continue;
                        }

                        game.GameMetadata = CloneMetadata(game.GameMetadata.Value);
                    }
                }

                if (game.GameMetadata.Value.Id > 0)
                {
                    usedMetadataIds.Add(game.GameMetadata.Value.Id);
                }

                game.GameMetadataId = game.GameMetadata.Value.Id;
                result.Add(game);
            }

            return result;
        }

        private GameMetadata CloneMetadata(GameMetadata metadata)
        {
            var metadataCopy = metadata.JsonClone();
            metadataCopy.Id = 0;

            return _gameMetadataService.Insert(metadataCopy);
        }

        private static bool SameGame(Game a, Game b)
        {
            return GameIdentity.IsSame(a.GameMetadata.Value, b.GameMetadata.Value);
        }
    }
}
