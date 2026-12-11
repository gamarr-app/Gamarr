using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Blocklisting;
using NzbDrone.Core.History;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.CustomFormats
{
    public interface ICustomFormatCalculationService
    {
        List<CustomFormat> ParseCustomFormat(RemoteGame remoteGame, long size);
        List<CustomFormat> ParseCustomFormat(GameFile gameFile, Game game);
        List<CustomFormat> ParseCustomFormat(GameFile gameFile);
        List<CustomFormat> ParseCustomFormat(Blocklist blocklist, Game game);
        List<CustomFormat> ParseCustomFormat(GameHistory history, Game game);
        List<CustomFormat> ParseCustomFormat(LocalGame localGame);
    }

    public class CustomFormatCalculationService : ICustomFormatCalculationService
    {
        private readonly ICustomFormatService _formatService;
        private readonly Logger _logger;

        public CustomFormatCalculationService(ICustomFormatService formatService, Logger logger)
        {
            _formatService = formatService;
            _logger = logger;
        }

        public List<CustomFormat> ParseCustomFormat(RemoteGame remoteGame, long size)
        {
            var input = new CustomFormatInput
            {
                GameInfo = remoteGame.ParsedGameInfo,
                Game = remoteGame.Game,
                Size = size,
                Languages = remoteGame.Languages,
                IndexerFlags = remoteGame.Release?.IndexerFlags ?? 0
            };

            return ParseCustomFormat(input);
        }

        public List<CustomFormat> ParseCustomFormat(GameFile gameFile, Game game)
        {
            return ParseCustomFormat(gameFile, game, _formatService.All());
        }

        public List<CustomFormat> ParseCustomFormat(GameFile gameFile)
        {
            return ParseCustomFormat(gameFile, gameFile.Game, _formatService.All());
        }

        public List<CustomFormat> ParseCustomFormat(Blocklist blocklist, Game game)
        {
            var parsed = Parser.Parser.ParseGameTitle(blocklist.SourceTitle);

            var gameInfo = new ParsedGameInfo
            {
                GameTitles = new List<string> { game.Title },
                SimpleReleaseTitle = parsed?.SimpleReleaseTitle ?? blocklist.SourceTitle.SimplifyReleaseTitle(),
                ReleaseTitle = parsed?.ReleaseTitle ?? blocklist.SourceTitle,
                Year = game.Year,
                Edition = parsed?.Edition,
                Quality = blocklist.Quality,
                Languages = blocklist.Languages,
                ReleaseGroup = parsed?.ReleaseGroup
            };

            var input = new CustomFormatInput
            {
                GameInfo = gameInfo,
                Game = game,
                Size = blocklist.Size ?? 0,
                Languages = blocklist.Languages,
                IndexerFlags = blocklist.IndexerFlags
            };

            return ParseCustomFormat(input);
        }

        public List<CustomFormat> ParseCustomFormat(GameHistory history, Game game)
        {
            var parsed = Parser.Parser.ParseGameTitle(history.SourceTitle);

            long.TryParse(history.Data.GetValueOrDefault("size"), out var size);
            Enum.TryParse(history.Data.GetValueOrDefault("indexerFlags"), true, out IndexerFlags indexerFlags);

            var gameInfo = new ParsedGameInfo
            {
                GameTitles = new List<string> { game.Title },
                SimpleReleaseTitle = parsed?.SimpleReleaseTitle ?? history.SourceTitle.SimplifyReleaseTitle(),
                ReleaseTitle = parsed?.ReleaseTitle ?? history.SourceTitle,
                Year = game.Year,
                Edition = parsed?.Edition,
                Quality = history.Quality,
                Languages = history.Languages,
                ReleaseGroup = parsed?.ReleaseGroup,
            };

            var input = new CustomFormatInput
            {
                GameInfo = gameInfo,
                Game = game,
                Size = size,
                Languages = history.Languages,
                IndexerFlags = indexerFlags
            };

            return ParseCustomFormat(input);
        }

        public List<CustomFormat> ParseCustomFormat(LocalGame localGame)
        {
            var gameInfo = GetDownloadedGameInfo(
                localGame.Game,
                localGame.GrabTitle,
                localGame.SceneName,
                localGame.SceneName.IsNotNullOrWhiteSpace() ? localGame.SceneName : Path.GetFileName(localGame.Path),
                localGame.Quality,
                localGame.Languages,
                localGame.ReleaseGroup,
                localGame.Edition);

            var input = new CustomFormatInput
            {
                GameInfo = gameInfo,
                Game = localGame.Game,
                Size = localGame.Size,
                Languages = localGame.Languages,
                IndexerFlags = localGame.IndexerFlags,
                Filename = Path.GetFileName(localGame.Path)
            };

            return ParseCustomFormat(input);
        }

        // The one place a downloaded release (a LocalGame about to be imported, a
        // GameFile already imported) becomes the text custom formats are matched
        // against. A new release is scored on its full indexer title, so a file
        // scored on a shorter name of its own (the torrent's folder name, the
        // file name) reads as having fewer formats than the very release it came
        // from, and every release then looks like an upgrade (#298). When the
        // title the release was grabbed as is known, both sides read it, parsed
        // the way a search result is; otherwise the file's own name is all there
        // is. The stored release group and edition are kept when the names gave
        // one, and the grab title only fills what they left out.
        private static ParsedGameInfo GetDownloadedGameInfo(Game game,
                                                             string grabTitle,
                                                             string releaseTitle,
                                                             string ownName,
                                                             QualityModel quality,
                                                             List<Language> languages,
                                                             string releaseGroup,
                                                             string edition)
        {
            var gameInfo = new ParsedGameInfo
            {
                GameTitles = new List<string> { game.Title },
                Year = game.Year,
                Quality = quality,
                Languages = languages,
                ReleaseGroup = releaseGroup,
                Edition = edition
            };

            if (grabTitle.IsNullOrWhiteSpace())
            {
                gameInfo.SimpleReleaseTitle = (ownName ?? string.Empty).SimplifyReleaseTitle();
                gameInfo.ReleaseTitle = releaseTitle;

                return gameInfo;
            }

            var parsed = Parser.Parser.ParseGameTitle(grabTitle);

            gameInfo.SimpleReleaseTitle = parsed?.SimpleReleaseTitle ?? grabTitle.SimplifyReleaseTitle();
            gameInfo.ReleaseTitle = parsed?.ReleaseTitle ?? grabTitle;

            if (gameInfo.ReleaseGroup.IsNullOrWhiteSpace())
            {
                gameInfo.ReleaseGroup = parsed?.ReleaseGroup;
            }

            if (gameInfo.Edition.IsNullOrWhiteSpace())
            {
                gameInfo.Edition = parsed?.Edition;
            }

            return gameInfo;
        }

        private List<CustomFormat> ParseCustomFormat(CustomFormatInput input)
        {
            return ParseCustomFormat(input, _formatService.All());
        }

        private static List<CustomFormat> ParseCustomFormat(CustomFormatInput input, List<CustomFormat> allCustomFormats)
        {
            var matches = new List<CustomFormat>();

            foreach (var customFormat in allCustomFormats)
            {
                var specificationMatches = customFormat.Specifications
                    .GroupBy(t => t.GetType())
                    .Select(g => new SpecificationMatchesGroup
                    {
                        Matches = g.ToDictionary(t => t, t => t.IsSatisfiedBy(input))
                    })
                    .ToList();

                if (specificationMatches.All(x => x.DidMatch))
                {
                    matches.Add(customFormat);
                }
            }

            return matches.OrderBy(x => x.Name).ToList();
        }

        private List<CustomFormat> ParseCustomFormat(GameFile gameFile, Game game, List<CustomFormat> allCustomFormats)
        {
            var releaseTitle = string.Empty;

            if (gameFile.SceneName.IsNotNullOrWhiteSpace())
            {
                _logger.Trace("Using scene name for release title: {0}", gameFile.SceneName);
                releaseTitle = gameFile.SceneName;
            }
            else if (gameFile.OriginalFilePath.IsNotNullOrWhiteSpace())
            {
                _logger.Trace("Using original file path for release title: {0}", Path.GetFileName(gameFile.OriginalFilePath));
                releaseTitle = Path.GetFileName(gameFile.OriginalFilePath);
            }
            else if (gameFile.RelativePath.IsNotNullOrWhiteSpace())
            {
                _logger.Trace("Using relative path for release title: {0}", Path.GetFileName(gameFile.RelativePath));
                releaseTitle = Path.GetFileName(gameFile.RelativePath);
            }

            var gameInfo = GetDownloadedGameInfo(
                game,
                gameFile.GrabTitle,
                gameFile.SceneName,
                releaseTitle,
                gameFile.Quality,
                gameFile.Languages,
                gameFile.ReleaseGroup,
                gameFile.Edition);

            var input = new CustomFormatInput
            {
                GameInfo = gameInfo,
                Game = game,
                Size = gameFile.Size,
                Languages = gameFile.Languages,
                IndexerFlags = gameFile.IndexerFlags,
                Filename = Path.GetFileName(gameFile.RelativePath)
            };

            return ParseCustomFormat(input, allCustomFormats);
        }
    }
}
