using System;
using System.Collections.Generic;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// Parses the user's "Ignored File Extensions" setting and answers whether a
    /// file extension is on it.
    ///
    /// Every entry is either a literal extension (".nfo", "nfo") or a simple
    /// wildcard pattern: "?" for exactly one character, "*" for any run of
    /// characters (including none), and a character class such as "[r-z]",
    /// "[0-9]" or "[!0-9]" for one character out of a set. So the 1,900 entries
    /// that cover every split-archive part collapse to "[r-z][0-9][0-9]" and
    /// "[0-9][0-9][0-9]". Mind that "r??" would match ".rar" as well.
    ///
    /// Patterns are deliberately not regular expressions. A user-supplied regex
    /// can backtrack catastrophically, and this runs for every file of every
    /// scan. A pattern is compiled into a flat token list and matched with the
    /// classic two-pointer glob walk, which takes at most (input length x
    /// pattern length) steps whatever the pattern says, and the pattern length
    /// is capped. Matching is case-insensitive, like the literals always were.
    ///
    /// Literals behave exactly as before: only the last extension of a file
    /// name is compared.
    /// </summary>
    public class IgnoredExtensionMatcher
    {
        public const int MaxEntryLength = 64;

        private static readonly char[] EntrySeparators = { ',', ';', '\n', '\r' };
        private static readonly char[] WildcardCharacters = { '*', '?', '[' };

        private readonly HashSet<string> _literals;
        private readonly List<ExtensionPattern> _patterns;
        private readonly List<string> _errors;

        private IgnoredExtensionMatcher(HashSet<string> literals, List<ExtensionPattern> patterns, List<string> errors)
        {
            _literals = literals;
            _patterns = patterns;
            _errors = errors;
        }

        /// <summary>
        /// The literal extensions, lower-case with a leading dot.
        /// </summary>
        public IReadOnlyCollection<string> Literals => _literals;

        /// <summary>
        /// One message per entry that is not a valid literal or pattern. Such an
        /// entry never matches anything; the API refuses to save a setting that
        /// has any.
        /// </summary>
        public IReadOnlyList<string> Errors => _errors;

        /// <summary>
        /// Tolerates a leading dot or none, stray whitespace, empty segments and
        /// ";" or newline separators.
        /// </summary>
        public static IgnoredExtensionMatcher Parse(string setting)
        {
            var literals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var patterns = new List<ExtensionPattern>();
            var errors = new List<string>();

            if (!string.IsNullOrWhiteSpace(setting))
            {
                foreach (var raw in setting.Split(EntrySeparators, StringSplitOptions.RemoveEmptyEntries))
                {
                    var entry = raw.Trim().TrimStart('.').Trim();

                    if (entry.Length == 0)
                    {
                        continue;
                    }

                    if (entry.Length > MaxEntryLength)
                    {
                        errors.Add($"'{entry.Substring(0, 16)}...' is longer than {MaxEntryLength} characters");
                        continue;
                    }

                    if (entry.IndexOfAny(WildcardCharacters) < 0)
                    {
                        literals.Add("." + entry.ToLowerInvariant());
                        continue;
                    }

                    var pattern = ExtensionPattern.TryParse(entry, out var error);

                    if (pattern == null)
                    {
                        errors.Add($"'{entry}': {error}");
                        continue;
                    }

                    patterns.Add(pattern);
                }
            }

            return new IgnoredExtensionMatcher(literals, patterns, errors);
        }

        /// <param name="extension">An extension as returned by Path.GetExtension, with or without its dot.</param>
        public bool IsMatch(string extension)
        {
            if (string.IsNullOrEmpty(extension))
            {
                return false;
            }

            var withoutDot = extension.TrimStart('.');

            if (withoutDot.Length == 0)
            {
                return false;
            }

            if (_literals.Contains("." + withoutDot))
            {
                return true;
            }

            foreach (var pattern in _patterns)
            {
                if (pattern.IsMatch(withoutDot))
                {
                    return true;
                }
            }

            return false;
        }

        private enum TokenKind
        {
            Literal,
            AnyOne,
            AnyRun,
            CharClass
        }

        private class Token
        {
            public TokenKind Kind { get; set; }
            public char Character { get; set; }
            public bool Negated { get; set; }
            public List<(char Low, char High)> Ranges { get; set; }

            public bool Matches(char c)
            {
                switch (Kind)
                {
                    case TokenKind.Literal:
                        return c == Character;
                    case TokenKind.AnyOne:
                        return true;
                    case TokenKind.CharClass:
                        var inClass = false;

                        foreach (var (low, high) in Ranges)
                        {
                            if (c >= low && c <= high)
                            {
                                inClass = true;
                                break;
                            }
                        }

                        return inClass != Negated;
                    default:
                        return false;
                }
            }
        }

        private class ExtensionPattern
        {
            private readonly Token[] _tokens;

            private ExtensionPattern(Token[] tokens)
            {
                _tokens = tokens;
            }

            public static ExtensionPattern TryParse(string text, out string error)
            {
                var tokens = new List<Token>();
                var i = 0;

                error = null;

                while (i < text.Length)
                {
                    var c = text[i];

                    if (c == '*')
                    {
                        // "**" is the same as "*"; collapsing keeps the match cost down.
                        if (tokens.Count == 0 || tokens[tokens.Count - 1].Kind != TokenKind.AnyRun)
                        {
                            tokens.Add(new Token { Kind = TokenKind.AnyRun });
                        }

                        i++;
                    }
                    else if (c == '?')
                    {
                        tokens.Add(new Token { Kind = TokenKind.AnyOne });
                        i++;
                    }
                    else if (c == '[')
                    {
                        var token = ParseClass(text, ref i, out error);

                        if (token == null)
                        {
                            return null;
                        }

                        tokens.Add(token);
                    }
                    else
                    {
                        tokens.Add(new Token { Kind = TokenKind.Literal, Character = char.ToLowerInvariant(c) });
                        i++;
                    }
                }

                return new ExtensionPattern(tokens.ToArray());
            }

            public bool IsMatch(string input)
            {
                var text = 0;
                var pattern = 0;
                var starPattern = -1;
                var starText = 0;

                while (text < input.Length)
                {
                    var c = char.ToLowerInvariant(input[text]);

                    if (pattern < _tokens.Length && _tokens[pattern].Kind == TokenKind.AnyRun)
                    {
                        // Remember where the run started; try it empty first.
                        starPattern = pattern;
                        starText = text;
                        pattern++;
                    }
                    else if (pattern < _tokens.Length && _tokens[pattern].Matches(c))
                    {
                        pattern++;
                        text++;
                    }
                    else if (starPattern >= 0)
                    {
                        // Let the last run swallow one more character and retry.
                        starText++;
                        text = starText;
                        pattern = starPattern + 1;
                    }
                    else
                    {
                        return false;
                    }
                }

                while (pattern < _tokens.Length && _tokens[pattern].Kind == TokenKind.AnyRun)
                {
                    pattern++;
                }

                return pattern == _tokens.Length;
            }

            private static Token ParseClass(string text, ref int index, out string error)
            {
                var i = index + 1;
                var negated = false;
                var ranges = new List<(char Low, char High)>();

                error = null;

                if (i < text.Length && (text[i] == '!' || text[i] == '^'))
                {
                    negated = true;
                    i++;
                }

                while (i < text.Length && text[i] != ']')
                {
                    var low = char.ToLowerInvariant(text[i]);

                    // "a-z" is a range; a "-" first or last in the class is a plain dash.
                    if (i + 2 < text.Length && text[i + 1] == '-' && text[i + 2] != ']')
                    {
                        var high = char.ToLowerInvariant(text[i + 2]);

                        if (high < low)
                        {
                            error = $"the range '{text[i]}-{text[i + 2]}' runs backwards";

                            return null;
                        }

                        ranges.Add((low, high));
                        i += 3;
                    }
                    else
                    {
                        ranges.Add((low, low));
                        i++;
                    }
                }

                if (i >= text.Length)
                {
                    error = "'[' is never closed with ']'";

                    return null;
                }

                if (ranges.Count == 0)
                {
                    error = "'[]' lists no characters";

                    return null;
                }

                index = i + 1;

                return new Token { Kind = TokenKind.CharClass, Negated = negated, Ranges = ranges };
            }
        }
    }
}
