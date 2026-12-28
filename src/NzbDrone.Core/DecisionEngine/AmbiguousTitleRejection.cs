using NLog;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine
{
    // Per-platform duplicates (the same game added once per platform) make a
    // title-only match ambiguous: a normal library state, not an error. The
    // release is rejected with a reason the user can act on instead of being
    // reported.
    internal static class AmbiguousTitleRejection
    {
        public static DownloadDecision Create(MultipleGamesFoundException e,
                                              ParsedGameInfo parsedGameInfo,
                                              ReleaseInfo report,
                                              ReleaseSourceType releaseSource,
                                              Logger logger)
        {
            logger.Warn("Release '{0}' matches more than one game in the library: {1}", report.Title, string.Join(", ", e.Games));

            // Without a ParsedGameInfo the interactive search view fails to
            // render the whole result set, so fall back to a title-only parse.
            parsedGameInfo ??= new ParsedGameInfo
            {
                Languages = LanguageParser.ParseLanguages(report.Title),
                Quality = QualityParser.ParseQuality(report.Title)
            };

            var remoteGame = new RemoteGame
            {
                Release = report,
                ReleaseSource = releaseSource,
                ParsedGameInfo = parsedGameInfo,
                Languages = parsedGameInfo.Languages,
            };

            return new DownloadDecision(remoteGame, new DownloadRejection(DownloadRejectionReason.UnknownGame, "Matches more than one game in the library. Search from the game you want it for instead."));
        }
    }
}
