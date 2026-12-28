using System.Linq;
using System.Text.RegularExpressions;
using FluentValidation;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Organizer
{
    // The rules for the Updates and DLC file formats.
    public static class ComponentFileNameValidation
    {
        // A token may carry a custom format ("{DLC Title:30}"), so the tails are open.
        private static readonly Regex UpdateVersionTokenRegex = new (@"\{[- ._\[(]*Update[- ._]Version(?::[ ,a-z0-9|+-]+)?[-} ._)\]]*\}",
                                                                            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex DlcTitleTokenRegex = new (@"\{[- ._\[(]*DLC[- ._](?:Clean)?Title(?::[ ,a-z0-9|+-]+)?[-} ._)\]]*\}",
                                                                            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TokenRegex = new (@"\{[^{}]*\}", RegexOptions.Compiled);

        // Blank is valid: it means "use the standard game format". A format has to
        // say which update / DLC it names, or every one of them would get the
        // same name and the second would be refused as already existing.
        public static IRuleBuilderOptions<T, string> ValidUpdateFileFormat<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            return ruleBuilder.Must(value => !FileNameValidation.HasIllegalCharacters(value))
                              .WithMessage(FileNameValidation.GetIllegalCharacterMessage)
                              .Must(value => !EscapesGameFolder(value))
                              .WithMessage("Must stay inside the game folder")
                              .Must(value => value.IsNullOrWhiteSpace() || UpdateVersionTokenRegex.IsMatch(value) || FileNameValidation.OriginalTokenRegex.IsMatch(value))
                              .WithMessage("Must contain the update version OR Original Title/Filename");
        }

        public static IRuleBuilderOptions<T, string> ValidDlcFileFormat<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            return ruleBuilder.Must(value => !FileNameValidation.HasIllegalCharacters(value))
                              .WithMessage(FileNameValidation.GetIllegalCharacterMessage)
                              .Must(value => !EscapesGameFolder(value))
                              .WithMessage("Must stay inside the game folder")
                              .Must(value => value.IsNullOrWhiteSpace() || DlcTitleTokenRegex.IsMatch(value) || FileNameValidation.OriginalTokenRegex.IsMatch(value))
                              .WithMessage("Must contain the DLC title OR Original Title/Filename");
        }

        private static bool EscapesGameFolder(string value)
        {
            if (value.IsNullOrWhiteSpace())
            {
                return false;
            }

            // A ".." segment walks out of the folder, and a literal drive ("C:")
            // restarts the path on Windows. A colon inside a token ("{DLC Title:30}")
            // is its own syntax and not part of the path.
            var literal = TokenRegex.Replace(value, string.Empty);

            return literal.Split('\\', '/').Any(segment => segment.Trim() == "..") || literal.Contains(':');
        }
    }
}
