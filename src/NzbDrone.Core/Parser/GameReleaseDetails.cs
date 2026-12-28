using NLog;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    // What a release name says that only a game release does. Read after the
    // release group, which tells some platforms apart.
    internal static class GameReleaseDetails
    {
        public static void Read(ParsedGameInfo result, string title, Logger logger)
        {
            result.GameVersion = GameVersionParser.Parse(title);
            if (result.GameVersion.HasValue)
            {
                logger.Debug("Game version parsed: {0}", result.GameVersion);
            }

            result.ContentType = ContentTypeParser.ParseContentType(title);
            if (result.ContentType != ReleaseContentType.Unknown)
            {
                logger.Debug("Content type parsed: {0}", result.ContentType);
            }

            result.Platform = PlatformParser.ParsePlatform(title, result.ReleaseGroup);
            result.PlatformString = PlatformParser.ParsePlatformString(title, result.ReleaseGroup);
            if (result.Platform != PlatformFamily.Unknown)
            {
                logger.Debug("Platform parsed: {0} ({1})", result.Platform, result.PlatformString);
            }
        }
    }
}
