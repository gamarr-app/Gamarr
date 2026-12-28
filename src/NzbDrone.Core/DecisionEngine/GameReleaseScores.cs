using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine
{
    // The parts of a release's rank that only a game has.
    internal static class GameReleaseScores
    {
        // 1 when the release states the same region as the installed base game,
        // 0 when there is nothing to go on. Only add-on releases can match a
        // base edition, and only a base file that states a region gives anything
        // to match against, so every other case scores 0 and leaves the ordering
        // to the comparers that follow.
        public static int ForRegionMatch(RemoteGame remoteGame)
        {
            var contentType = remoteGame.ParsedGameInfo?.ContentType ?? ReleaseContentType.Unknown;

            if (!contentType.IsAddOn(remoteGame.ParsedGameInfo?.Quality))
            {
                return 0;
            }

            var baseFile = remoteGame.Game?.GameFile;

            if (baseFile == null)
            {
                return 0;
            }

            var baseRegions = ConsoleTitleParser.ParseRegions(baseFile.GetSceneOrFileName());

            if (baseRegions.Count == 0)
            {
                return 0;
            }

            return ConsoleTitleParser.ParseRegions(remoteGame.Release?.Title).Overlaps(baseRegions) ? 1 : 0;
        }

        // Prefer releases that include DLC over base game only.
        // Higher is better: BaseGameWithAllDlc (2) > BaseGame/Unknown (1) > Others (0)
        public static int ForContentType(ReleaseContentType contentType)
        {
            return contentType switch
            {
                ReleaseContentType.BaseGameWithAllDlc => 2,
                ReleaseContentType.BaseGame => 1,
                ReleaseContentType.Unknown => 1,
                ReleaseContentType.Expansion => 1,
                _ => 0
            };
        }
    }
}
