using System;
using System.Collections.Generic;
using System.IO;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Games
{
    public interface IAddGameService
    {
        Game AddGame(Game newGame);
        List<Game> AddGames(List<Game> newGames, bool ignoreErrors = false);
    }

    public class AddGameService : IAddGameService
    {
        // Validation reads the library and the insert writes it, so two
        // overlapping adds of the same title (a double-submitted add dialog,
        // an import-list sync racing a manual add) both passed the duplicate
        // and path checks and both inserted. Serialise check-then-insert.
        private static readonly object AddLock = new object();

        private readonly IGameService _gameService;
        private readonly IGameSourceLookup _sourceLookup;
        private readonly IAddGamePlatformService _platformService;
        private readonly IGameMetadataRowAssigner _metadataRows;
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly IAddGameValidator _addGameValidator;
        private readonly Logger _logger;

        public AddGameService(IGameService gameService,
                                IGameSourceLookup sourceLookup,
                                IAddGamePlatformService platformService,
                                IGameMetadataRowAssigner metadataRows,
                                IBuildFileNames fileNameBuilder,
                                IAddGameValidator addGameValidator,
                                Logger logger)
        {
            _gameService = gameService;
            _sourceLookup = sourceLookup;
            _platformService = platformService;
            _metadataRows = metadataRows;
            _fileNameBuilder = fileNameBuilder;
            _addGameValidator = addGameValidator;
            _logger = logger;
        }

        public Game AddGame(Game newGame)
        {
            Ensure.That(newGame, () => newGame).IsNotNull();

            // The metadata fetch is a network call; keep it outside the lock.
            newGame = AddSkyhookData(newGame);

            lock (AddLock)
            {
                return AddGameLocked(newGame);
            }
        }

        private Game AddGameLocked(Game newGame)
        {
            newGame = SetPropertiesAndValidate(newGame);

            _logger.Info("Adding Game {0} Platform: {1} Path: [{2}]", newGame, newGame.Platform, newGame.Path);

            _platformService.LogPathMismatch(newGame);

            _metadataRows.Assign(newGame);

            _gameService.UpdateTags(newGame);

            _gameService.AddGame(newGame);

            return newGame;
        }

        public List<Game> AddGames(List<Game> newGames, bool ignoreErrors = false)
        {
            lock (AddLock)
            {
                return AddGamesLocked(newGames, ignoreErrors);
            }
        }

        private List<Game> AddGamesLocked(List<Game> newGames, bool ignoreErrors)
        {
            var added = DateTime.UtcNow;
            var gamesToAdd = new List<Game>();

            foreach (var m in newGames)
            {
                if (m.Path.IsNullOrWhiteSpace())
                {
                    _logger.Info("Adding Game {0} Root Folder Path: [{1}]", m, m.RootFolderPath);
                }
                else
                {
                    _logger.Info("Adding Game {0} Path: [{1}]", m, m.Path);
                }

                try
                {
                    var game = AddSkyhookData(m);
                    game = SetPropertiesAndValidate(game);

                    game.Added = added;

                    GameMetadataRowAssigner.EnsureNotBatchDuplicate(game, gamesToAdd);

                    gamesToAdd.Add(game);
                }
                catch (ValidationException ex)
                {
                    if (!ignoreErrors)
                    {
                        throw;
                    }

                    _logger.Debug("IgdbId {0} was not added due to validation failures. {1}", m.IgdbId, ex.Message);
                }
            }

            return _gameService.AddGames(_metadataRows.Assign(gamesToAdd, ignoreErrors));
        }

        private Game AddSkyhookData(Game newGame)
        {
            var game = new Game();

            game.GameMetadata = _sourceLookup.FindForAdd(newGame);
            game.ApplyChanges(newGame);
            _platformService.ApplyMetadataPlatform(game);

            return game;
        }

        private Game SetPropertiesAndValidate(Game newGame)
        {
            if (string.IsNullOrWhiteSpace(newGame.Path))
            {
                _platformService.ApplyDefaultRootFolder(newGame);

                // Nothing left to build a path from. Report the missing
                // configuration rather than letting Path.Combine throw an
                // ArgumentNullException at a caller that never touched a path.
                if (newGame.RootFolderPath.IsNullOrWhiteSpace())
                {
                    throw new ValidationException(new List<ValidationFailure>
                                                  {
                                                      new ValidationFailure(nameof(newGame.RootFolderPath), PlatformRootFolderService.NoDefaultRootFolderError(newGame.Platform))
                                                  });
                }

                var folderName = _fileNameBuilder.GetGameFolder(newGame);
                newGame.Path = Path.Combine(newGame.RootFolderPath, folderName).CollapseSeparators();
            }
            else
            {
                newGame.Path = newGame.Path.CollapseSeparators();
            }

            newGame.GameMetadata.Value.CleanTitle = newGame.Title.CleanGameTitle();
            newGame.GameMetadata.Value.SortTitle = GameTitleNormalizer.Normalize(newGame.Title, newGame.IgdbId);
            newGame.Added = DateTime.UtcNow;

            var validationResult = _addGameValidator.Validate(newGame);

            if (!validationResult.IsValid)
            {
                throw new ValidationException(validationResult.Errors);
            }

            return newGame;
        }
    }
}
