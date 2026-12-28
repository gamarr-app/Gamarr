using System.Collections.Generic;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.CustomFormats
{
    internal static class DownloadedReleaseInfo
    {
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
        public static ParsedGameInfo For(Game game,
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
    }
}
