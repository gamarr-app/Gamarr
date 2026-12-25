using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.Parser
{
    public static class PlatformParser
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(PlatformParser));

        // PlayStation platforms
        private static readonly Regex PlayStation5Regex = new Regex(
            @"\b(?:PS5|PlayStation\s*5)\b|\[(?:PS5|PlayStation\s*5)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex PlayStation4Regex = new Regex(
            @"\b(?:PS4|PlayStation\s*4)\b|\[(?:PS4|PlayStation\s*4)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "PS3/4", "PS4/5": one release for several consoles, naming the later
        // ones by their number alone
        private static readonly Regex PlayStationNumberListRegex = new Regex(
            @"\b(?:PS|PlayStation\s*)(?<number>[345])(?:\s*[/&]\s*(?<number>[345]))+\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex PlayStation3Regex = new Regex(
            @"\b(?:PS3|Ps3|PlayStation\s*3)\b|\[(?:PS3|Ps3|PlayStation\s*3)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex PSVitaRegex = new Regex(
            @"\b(?:PSV(?:ita)?|PS\s*Vita)\b|\[(?:PSV(?:ita)?|PS\s*Vita)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex PSPRegex = new Regex(
            @"\b(?:PSP)\b|\[(?:PSP)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Xbox platforms
        private static readonly Regex XboxSeriesRegex = new Regex(
            @"\b(?:Xbox\s*Series\s*[XS]|XSX|XSS)\b|\[(?:Xbox\s*Series\s*[XS]|XSX|XSS)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex XboxOneRegex = new Regex(
            @"\b(?:Xbox\s*One|XB1|XBONE)\b|\[(?:Xbox\s*One|XB1|XBONE)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex Xbox360Regex = new Regex(
            @"\b(?:Xbox\s*360|X360|XB360)\b|\[(?:Xbox\s*360|X360|XB360)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex XboxRegex = new Regex(
            @"\bXbox\b|(?<!(?<!\d)\d{1,3}(?:[.,]\d+)?\s*)\bXB\b|\[(?:Xbox|XB)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Nintendo platforms
        // Switch 2 is checked before SwitchRegex, whose \bSwitch\b would also
        // match "Nintendo Switch 2". NS2 alone is not accepted: it is also the
        // common abbreviation of the PC game Natural Selection 2, so it only
        // counts bracketed ("[NS2]") or beside a Switch dump container token.
        private static readonly Regex Switch2Regex = new Regex(
            @"\b(?:Nintendo\s*)?Switch\s*2\b|\b(?:NSW2|NSwitch2)\b|\[(?:NS2|NSW2|Switch\s*2|Nintendo\s*Switch\s*2)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex Switch2AbbreviationRegex = new Regex(
            @"\bNS2\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The forms that name the console outright wherever they stand: "Nintendo
        // Switch" and "NSwitch".
        //
        // The bare words are NOT here. "Switch" is a word ("Kill Switch", "Time
        // Switch S01E03") and NSW is overwhelmingly New South Wales ("NSW vs QLD"):
        // on their own, about 320 of the 883 non-game names in a sweep of real
        // release names were tagged Switch. They count only beside a corroborating
        // marker, below.
        private static readonly Regex SwitchRegex = new Regex(
            @"\b(?:NSwitch|Nintendo\s*Switch)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The platform alone in brackets, the way a tracker tags it: "[Switch]",
        // "(SWITCH)", "[NSW]".
        private static readonly Regex SwitchTagRegex = new Regex(
            @"[\[(]\s*(?:Switch|NSwitch)\s*[\])]|\[NSW\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex BareSwitchRegex = new Regex(
            @"\bSwitch\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // A bare "Switch" that is said to be the platform a release is for: "for
        // Switch", "on Switch", "Switch port", "Switch edition".
        private static readonly Regex SwitchPhraseRegex = new Regex(
            @"\b(?:for|on)\s+(?:the\s+)?Switch\b|\bSwitch\s+(?:1\s+)?(?:port|version|edition)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "Nintendo" corroborates a bare "Switch" unless it is the name of another
        // Nintendo platform: "Mighty Switch Force! - Nintendo 3DS" is a 3DS game.
        private static readonly Regex NintendoRegex = new Regex(
            @"\bNintendo\b(?![\s._-]*(?:3DS|2DS|DSi?\b|Wii|Game\s*Boy|GB[AC]?\b|64\b|GameCube|NES\b|SNES\b|Famicom))",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // A platform FIELD (a tracker's "[Switch / Multi-Language / ...]") holds the
        // platform, so the bare word is the platform there.
        private static readonly Regex BareSwitchNameRegex = new Regex(
            @"^\s*(?:Switch|NSW)\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The dump container names double as platform tags in the wild:
        // "Kirby and the Forgotten Land [NSP]" carries no other Switch marker,
        // and bracketed like that it is not a file extension either, so the
        // extension fallback below never sees it.
        private static readonly Regex SwitchContainerRegex = new Regex(
            @"\b(?:NSP|NSZ|XCI)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Same idea for Switch 2: a .nup is a Switch 2-only package container
        // (a base package plus its updates, wrapped with TLV metadata, as read
        // by Switch 2 tooling such as Eglantine's AppLoader_NUP), so a bare
        // "[NUP]" token names the platform as surely as "[NSP]" names Switch.
        // Checked in IsSwitch2, i.e. before the Switch regexes, so a release
        // carrying both "Switch" and "NUP" is placed on Switch 2.
        private static readonly Regex Switch2ContainerRegex = new Regex(
            @"\bNUP\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Verified Nintendo Switch release-group names. Group names are a
        // weaker signal than a container token (a group could theoretically
        // reuse a name across scenes), so this list only exists to cover
        // group names that glue directly onto a container token with no
        // separator, defeating SwitchContainerRegex's own \b boundary.
        // "SuperXCi" is the observed case: "SuperXCi" has no word break
        // between "Super" and "XCi", so \bXCI\b never matches, e.g.
        // "Pokemon Lets Go Pikachu v1 0 1 SuperXCi CLC".
        //
        // In a live corpus check, the two SuperXCi titles turned out to be
        // redundant (the same game was already reachable via other releases
        // that clear SwitchRegex/SwitchContainerRegex, e.g. "...NSW-VENOM"
        // and "...NSW LiGHTFORCE" rows), and other real Switch groups seen in
        // that corpus (VENOM, LiGHTFORCE, SUXXORS) already pass through NSW
        // adjacency without needing to be listed here. So this entry is a
        // small correctness fix for a future title released Switch-exclusive
        // by this group, not a fix for a current acquisition gap.
        //
        // Add a name here only when BOTH hold: (1) concrete evidence (a real
        // corpus title or an existing test) that it is a Switch-exclusive
        // release group, and (2) it is not already reachable via
        // SwitchRegex/SwitchContainerRegex adjacency in the same title — if
        // it's already reachable, adding it here only grows the maintenance
        // surface for no gain. Do not add bare/short tokens (e.g. a 3-letter
        // tag that could be a group, a region code, or noise — that is the
        // same collision class as the NSW/"New South Wales" false positive,
        // which is why SwitchRegex no longer accepts a bare NSW) or common
        // words, even if they co-occur with a verified group in a blocked title.
        private static readonly Regex SwitchReleaseGroupRegex = new Regex(
            @"\bSuperXCi\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex WiiURegex = new Regex(
            @"\b(?:Wii\s*U|WiiU)\b|\[(?:Wii\s*U|WiiU)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex WiiRegex = new Regex(
            @"\b(?:Wii)\b|\[(?:Wii)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex Nintendo3DSRegex = new Regex(
            @"\b(?:3DS|N3DS|Nintendo\s*3DS)\b|\[(?:3DS|N3DS|Nintendo\s*3DS)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex NintendoDSRegex = new Regex(
            @"\b(?:NDS|Nintendo\s*DS)\b|\[(?:NDS|Nintendo\s*DS)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex NintendoGBARegex = new Regex(
            @"\b(?:GBA|Game\s*Boy\s*Advance|Nintendo\s*Game\s*Boy\s*Advance)\b|\[(?:GBA|Game\s*Boy\s*Advance|Nintendo\s*Game\s*Boy\s*Advance)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex NintendoGBCRegex = new Regex(
            @"\b(?:GBC|Game\s*Boy\s*Color|Nintendo\s*Game\s*Boy\s*Color)\b|\[(?:GBC|Game\s*Boy\s*Color|Nintendo\s*Game\s*Boy\s*Color)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex NintendoGBRegex = new Regex(
            @"(?<!(?<!\d)\d{1,3}(?:[.,]\d+)?[\s-]*)\bGB\b|\b(?:Game\s*Boy|Nintendo\s*Game\s*Boy)\b|\[(?:GB|Game\s*Boy|Nintendo\s*Game\s*Boy)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // PC/Mac/Linux platforms
        private static readonly Regex MacRegex = new Regex(
            @"\b(?:MAC|macOS|OSX|Mac\s*OS)\b|\[(?:MAC|macOS|OSX|Mac\s*OS)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex LinuxRegex = new Regex(
            @"\b(?:Linux|LNX)\b|\[(?:Linux|LNX)\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Console dump/ROM container extensions. These belong to exactly one
        // platform, so a bare "Game Title [0100ABC000][v0].nsp" can be placed
        // even though the title carries no platform token at all. Only checked
        // after every title regex above, so an explicit tag always wins.
        // .nup is the Switch 2 package container and maps to Switch 2, not Switch.
        // .iso is deliberately absent: PS2/PSP/Wii/GameCube and plain PC discs
        // all use it, so it says nothing about the platform.
        //
        // This table is also what says which platforms have a file format of
        // their own at all (see HasConsoleExtensions), which the import side
        // uses to tell a console release from a PC one.
        private static readonly Dictionary<string, PlatformFamily> ConsoleExtensions = new (StringComparer.OrdinalIgnoreCase)
        {
            { ".nsp", PlatformFamily.NintendoSwitch },
            { ".nsz", PlatformFamily.NintendoSwitch },
            { ".xci", PlatformFamily.NintendoSwitch },
            { ".xcz", PlatformFamily.NintendoSwitch },
            { ".nup", PlatformFamily.NintendoSwitch2 },
            { ".wux", PlatformFamily.NintendoWiiU },
            { ".wud", PlatformFamily.NintendoWiiU },
            { ".3ds", PlatformFamily.Nintendo3DS },
            { ".cia", PlatformFamily.Nintendo3DS }
        };

        // The separator is [.\s] rather than a literal dot because indexers do
        // not preserve it. Prowlarr hands real releases over with the dot
        // normalised to whitespace — the live title is
        // "Kirby and the Forgotten Land [01004D300C5AE000][v0] nsp" — so a
        // dot-only pattern matched none of them and this fallback never fired
        // on anything but hand-written fixtures.
        private static readonly Regex ConsoleExtensionRegex = new Regex(
            @"[.\s](?<extension>" + string.Join("|", ConsoleExtensions.Keys.Select(e => e.TrimStart('.'))) + @")\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Parse platform from release title
        /// </summary>
        /// <param name="title">Release title to parse</param>
        /// <returns>Detected platform family, or Unknown if not detected</returns>
        public static PlatformFamily ParsePlatform(string title)
        {
            var platform = ParseTaggedPlatform(title);

            if (platform != PlatformFamily.Unknown || string.IsNullOrWhiteSpace(title))
            {
                return platform;
            }

            return ParsePlatformFromReleaseGroup(ReleaseGroupParser.ParseReleaseGroup(title));
        }

        /// <summary>
        /// Parse platform from release title, with the release group the caller
        /// has already parsed from it, so that it is not read a second time.
        /// </summary>
        /// <param name="title">Release title to parse</param>
        /// <param name="releaseGroup">The release group of that title, if it has one</param>
        /// <returns>Detected platform family, or Unknown if not detected</returns>
        public static PlatformFamily ParsePlatform(string title, string releaseGroup)
        {
            var platform = ParseTaggedPlatform(title);

            return platform != PlatformFamily.Unknown ? platform : ParsePlatformFromReleaseGroup(releaseGroup);
        }

        private static PlatformFamily ParseTaggedPlatform(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return PlatformFamily.Unknown;
            }

            // "Forza Horizon (homebrew port XBOX 360) for Nintendo Switch [NSP]" is
            // a Switch release: the port note names the SOURCE console, which is
            // not what the release is for. The target is read from the rest of the
            // name first. A name that says nothing else keeps the note's platform,
            // because there "(Switch port)" is all that places it.
            var withoutPortNote = ConsoleTitleParser.RemovePortNote(title);

            if (withoutPortNote != title)
            {
                var target = ParseNamedPlatform(withoutPortNote);

                if (target != PlatformFamily.Unknown)
                {
                    return target;
                }
            }

            return ParseNamedPlatform(title);
        }

        /// <summary>
        /// Parse a platform from a field that is known to hold a platform name
        /// ("Switch", "PS4"), not from a whole release name.
        /// </summary>
        /// <param name="platformName">The platform as a tracker wrote it</param>
        /// <returns>Detected platform family, or Unknown if not detected</returns>
        public static PlatformFamily ParsePlatformName(string platformName)
        {
            var platform = ParsePlatform(platformName);

            if (platform == PlatformFamily.Unknown && !string.IsNullOrWhiteSpace(platformName) && BareSwitchNameRegex.IsMatch(platformName))
            {
                return PlatformFamily.NintendoSwitch;
            }

            return platform;
        }

        private static PlatformFamily ParseNamedPlatform(string title)
        {
            // Check PlayStation platforms (most specific first)
            if (ParsePlayStationConsoles(title).Count > 1)
            {
                Logger.Trace("Detected more than one PlayStation console in title");
                return PlatformFamily.PlayStation;
            }

            if (PlayStation5Regex.IsMatch(title))
            {
                Logger.Trace("Detected PS5 platform in title");
                return PlatformFamily.SonyPS5;
            }

            if (PlayStation4Regex.IsMatch(title))
            {
                Logger.Trace("Detected PS4 platform in title");
                return PlatformFamily.SonyPS4;
            }

            if (PlayStation3Regex.IsMatch(title))
            {
                Logger.Trace("Detected PS3 platform in title");
                return PlatformFamily.SonyPS3;
            }

            if (PSVitaRegex.IsMatch(title))
            {
                Logger.Trace("Detected PS Vita platform in title");
                return PlatformFamily.SonyPSVita;
            }

            if (PSPRegex.IsMatch(title))
            {
                Logger.Trace("Detected PSP platform in title");
                return PlatformFamily.SonyPSP;
            }

            // Check Xbox platforms (most specific first)
            if (XboxSeriesRegex.IsMatch(title))
            {
                Logger.Trace("Detected Xbox Series X/S platform in title");
                return PlatformFamily.Xbox;
            }

            if (XboxOneRegex.IsMatch(title))
            {
                Logger.Trace("Detected Xbox One platform in title");
                return PlatformFamily.Xbox;
            }

            if (Xbox360Regex.IsMatch(title))
            {
                Logger.Trace("Detected Xbox 360 platform in title");
                return PlatformFamily.Xbox;
            }

            if (XboxRegex.IsMatch(title))
            {
                Logger.Trace("Detected Xbox platform in title");
                return PlatformFamily.Xbox;
            }

            // Check Nintendo platforms (most specific first)
            if (IsSwitch2(title))
            {
                Logger.Trace("Detected Nintendo Switch 2 platform in title");
                return PlatformFamily.NintendoSwitch2;
            }

            if (IsSwitch(title))
            {
                Logger.Trace("Detected Nintendo Switch platform in title");
                return PlatformFamily.NintendoSwitch;
            }

            if (WiiURegex.IsMatch(title))
            {
                Logger.Trace("Detected Wii U platform in title");
                return PlatformFamily.NintendoWiiU;
            }

            if (WiiRegex.IsMatch(title))
            {
                Logger.Trace("Detected Wii platform in title");
                return PlatformFamily.NintendoWii;
            }

            if (Nintendo3DSRegex.IsMatch(title))
            {
                Logger.Trace("Detected Nintendo 3DS platform in title");
                return PlatformFamily.Nintendo3DS;
            }

            if (NintendoDSRegex.IsMatch(title))
            {
                Logger.Trace("Detected Nintendo DS platform in title");
                return PlatformFamily.NintendoDS;
            }

            if (NintendoGBARegex.IsMatch(title))
            {
                Logger.Trace("Detected Game Boy Advance platform in title");
                return PlatformFamily.NintendoGBA;
            }

            if (NintendoGBCRegex.IsMatch(title))
            {
                Logger.Trace("Detected Game Boy Color platform in title");
                return PlatformFamily.NintendoGBC;
            }

            if (NintendoGBRegex.IsMatch(title))
            {
                Logger.Trace("Detected Game Boy platform in title");
                return PlatformFamily.NintendoGB;
            }

            // Check Mac/Linux
            if (MacRegex.IsMatch(title))
            {
                Logger.Trace("Detected Mac platform in title");
                return PlatformFamily.Mac;
            }

            if (LinuxRegex.IsMatch(title))
            {
                Logger.Trace("Detected Linux platform in title");
                return PlatformFamily.Linux;
            }

            // No platform token in the title - fall back to the file extension
            var extensionPlatform = ParsePlatformFromExtension(title);

            if (extensionPlatform != PlatformFamily.Unknown)
            {
                Logger.Trace("Detected {0} platform from file extension", extensionPlatform);
                return extensionPlatform;
            }

            // Nothing said what this is for. Unknown means "any" downstream;
            // never guess PC here, which would let PC repacks satisfy a console
            // entry.
            return PlatformFamily.Unknown;
        }

        /// <summary>
        /// Parse specific platform string from release title (for display)
        /// </summary>
        /// <param name="title">Release title to parse</param>
        /// <returns>Platform string like "PS3", "Xbox 360", "Switch", etc.</returns>
        public static string ParsePlatformString(string title)
        {
            var platform = ParseTaggedPlatformString(title);

            if (platform != null || string.IsNullOrWhiteSpace(title))
            {
                return platform;
            }

            return ParsePlatformStringFromReleaseGroup(ReleaseGroupParser.ParseReleaseGroup(title));
        }

        /// <summary>
        /// Parse specific platform string from release title, with the release group
        /// the caller has already parsed from it.
        /// </summary>
        /// <param name="title">Release title to parse</param>
        /// <param name="releaseGroup">The release group of that title, if it has one</param>
        /// <returns>Platform string like "PS3", "Xbox 360", "Switch", "PC", etc.</returns>
        public static string ParsePlatformString(string title, string releaseGroup)
        {
            return ParseTaggedPlatformString(title) ?? ParsePlatformStringFromReleaseGroup(releaseGroup);
        }

        private static string ParsePlatformStringFromReleaseGroup(string releaseGroup)
        {
            return ParsePlatformFromReleaseGroup(releaseGroup) == PlatformFamily.PC ? "PC" : null;
        }

        private static string ParseTaggedPlatformString(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return null;
            }

            // The target before the port note's source, as in ParsePlatform.
            var withoutPortNote = ConsoleTitleParser.RemovePortNote(title);

            if (withoutPortNote != title)
            {
                var target = ParseNamedPlatformString(withoutPortNote);

                if (target != null)
                {
                    return target;
                }
            }

            return ParseNamedPlatformString(title);
        }

        private static string ParseNamedPlatformString(string title)
        {
            // PlayStation
            var playStationConsoles = ParsePlayStationConsoles(title);

            if (playStationConsoles.Count > 1)
            {
                return string.Join("/", playStationConsoles);
            }

            if (PlayStation5Regex.IsMatch(title))
            {
                return "PS5";
            }

            if (PlayStation4Regex.IsMatch(title))
            {
                return "PS4";
            }

            if (PlayStation3Regex.IsMatch(title))
            {
                return "PS3";
            }

            if (PSVitaRegex.IsMatch(title))
            {
                return "PS Vita";
            }

            if (PSPRegex.IsMatch(title))
            {
                return "PSP";
            }

            // Xbox
            if (XboxSeriesRegex.IsMatch(title))
            {
                return "Xbox Series X";
            }

            if (XboxOneRegex.IsMatch(title))
            {
                return "Xbox One";
            }

            if (Xbox360Regex.IsMatch(title))
            {
                return "Xbox 360";
            }

            if (XboxRegex.IsMatch(title))
            {
                return "Xbox";
            }

            // Nintendo
            if (IsSwitch2(title))
            {
                return "Switch 2";
            }

            if (IsSwitch(title))
            {
                return "Switch";
            }

            if (WiiURegex.IsMatch(title))
            {
                return "Wii U";
            }

            if (WiiRegex.IsMatch(title))
            {
                return "Wii";
            }

            if (Nintendo3DSRegex.IsMatch(title))
            {
                return "3DS";
            }

            if (NintendoDSRegex.IsMatch(title))
            {
                return "NDS";
            }

            if (NintendoGBARegex.IsMatch(title))
            {
                return "GBA";
            }

            if (NintendoGBCRegex.IsMatch(title))
            {
                return "GBC";
            }

            if (NintendoGBRegex.IsMatch(title))
            {
                return "GB";
            }

            // Mac/Linux
            if (MacRegex.IsMatch(title))
            {
                return "Mac";
            }

            if (LinuxRegex.IsMatch(title))
            {
                return "Linux";
            }

            // Console dump extension, same fallback as ParsePlatform
            switch (ParsePlatformFromExtension(title))
            {
                case PlatformFamily.NintendoSwitch2:
                    return "Switch 2";
                case PlatformFamily.NintendoSwitch:
                    return "Switch";
                case PlatformFamily.NintendoWiiU:
                    return "Wii U";
                case PlatformFamily.Nintendo3DS:
                    return "3DS";
            }

            return null;
        }

        // Which of PS3, PS4 and PS5 a release names, oldest first. One naming
        // several is for any of them, which is what the generic PlayStation
        // family says.
        private static List<string> ParsePlayStationConsoles(string title)
        {
            var numbers = PlayStationNumberListRegex.Matches(title)
                                                    .SelectMany(m => m.Groups["number"].Captures)
                                                    .Select(c => c.Value)
                                                    .ToList();

            var consoles = new List<string>();

            if (numbers.Contains("3") || PlayStation3Regex.IsMatch(title))
            {
                consoles.Add("PS3");
            }

            if (numbers.Contains("4") || PlayStation4Regex.IsMatch(title))
            {
                consoles.Add("PS4");
            }

            if (numbers.Contains("5") || PlayStation5Regex.IsMatch(title))
            {
                consoles.Add("PS5");
            }

            return consoles;
        }

        // The title id is a platform marker in its own right (see SwitchTitleId):
        // "Hauntii [0100BB801B79C000]" has no other word in it that says Switch.
        // 01 names Switch and 04 names Switch 2.
        private static bool IsSwitch2(string title)
        {
            return Switch2Regex.IsMatch(title) ||
                   Switch2ContainerRegex.IsMatch(title) ||
                   (Switch2AbbreviationRegex.IsMatch(title) && SwitchContainerRegex.IsMatch(title)) ||
                   SwitchTitleId.ParsePlatform(title) == PlatformFamily.NintendoSwitch2;
        }

        // The bare words "Switch" and NSW prove nothing by themselves (see
        // SwitchRegex), so each needs a second marker: a container, a title id, the
        // NSW tail of a scene name, "Nintendo", a phrase that names the console, or
        // the brackets of a tracker's tag - on a release that is not a video.
        private static bool IsSwitch(string title)
        {
            return SwitchRegex.IsMatch(title) ||
                   (SwitchTagRegex.IsMatch(title) && !ConsoleTitleParser.IsVideoRelease(title)) ||
                   SwitchContainerRegex.IsMatch(title) ||
                   SwitchReleaseGroupRegex.IsMatch(title) ||
                   SwitchTitleId.ParsePlatform(title) == PlatformFamily.NintendoSwitch ||
                   ConsoleTitleParser.HasSwitchSceneTail(title) ||
                   SwitchPhraseRegex.IsMatch(title) ||
                   (BareSwitchRegex.IsMatch(title) && NintendoRegex.IsMatch(title));
        }

        /// <summary>
        /// Map an unambiguous console dump extension to its platform
        /// </summary>
        /// <param name="title">Release title to inspect</param>
        /// <returns>Detected platform family, or Unknown if the title does not end in one</returns>
        private static PlatformFamily ParsePlatformFromExtension(string title)
        {
            var match = ConsoleExtensionRegex.Match(title);

            if (!match.Success)
            {
                return PlatformFamily.Unknown;
            }

            return ConsoleExtensions.TryGetValue("." + match.Groups["extension"].Value, out var platform)
                ? platform
                : PlatformFamily.Unknown;
        }

        /// <summary>
        /// The platform a file's own extension names: ".nsp" is a Switch dump.
        /// Unknown for every extension that is not a console format of its own,
        /// ".iso" and ".bin" included.
        /// </summary>
        public static PlatformFamily ParseFileExtensionPlatform(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return PlatformFamily.Unknown;
            }

            return ConsoleExtensions.TryGetValue(Path.GetExtension(path), out var platform)
                ? platform
                : PlatformFamily.Unknown;
        }

        /// <summary>
        /// Whether the platform has a file format of its own (Switch: nsp, nsz,
        /// xci, xcz), so a release for it can be told from another platform's by
        /// the files it holds.
        /// </summary>
        public static bool HasConsoleExtensions(PlatformFamily platform)
        {
            return ConsoleExtensions.ContainsValue(platform);
        }

        // A scene group that only releases for PC says the platform when the name
        // carries no tag. It is the last resort, after every tag and the file
        // extension: an explicit platform in the name always wins, which is what
        // keeps a group that also does console titles from being read as PC.
        private static PlatformFamily ParsePlatformFromReleaseGroup(string releaseGroup)
        {
            if (SceneGroups.IsPcExclusive(releaseGroup))
            {
                Logger.Trace("Detected PC platform from release group {0}", releaseGroup);
                return PlatformFamily.PC;
            }

            return PlatformFamily.Unknown;
        }
    }
}
