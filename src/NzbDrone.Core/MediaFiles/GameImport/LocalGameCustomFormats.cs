using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport
{
    public static class LocalGameCustomFormats
    {
        // The custom formats of an import candidate and its score on the game's profile.
        public static void UpdateGameCustomFormats(this ICustomFormatCalculationService formatCalculator, LocalGame localGame)
        {
            localGame.CustomFormats = formatCalculator.ParseCustomFormat(localGame);
            localGame.CustomFormatScore = localGame.Game?.QualityProfile?.CalculateCustomFormatScore(localGame.CustomFormats) ?? 0;
        }
    }
}
