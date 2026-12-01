using System.IO;
using NLog;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    /// <summary>
    /// A library entry is one title on one platform (#150), and importing
    /// replaces that entry's base game. A release whose own platform is
    /// another one must therefore never land on it: a Switch 2 release
    /// imported onto the Switch entry silently replaced the Switch install
    /// (gamarr-app/Gamarr#278). Same rule the grab side applies in
    /// PlatformSpecification, applied to what is actually on disk.
    ///
    /// Lenient where the release is silent: an untagged release, or an entry
    /// with no platform, is accepted — only a positively detected platform
    /// that contradicts the entry's is rejected.
    /// </summary>
    public class PlatformMismatchSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public PlatformMismatchSpecification(Logger logger)
        {
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            var gamePlatform = localGame.Game?.Platform ?? PlatformFamily.Unknown;

            if (gamePlatform == PlatformFamily.Unknown)
            {
                return ImportSpecDecision.Accept();
            }

            var releasePlatform = DetectPlatform(localGame);

            if (releasePlatform == PlatformFamily.Unknown || IsCompatible(gamePlatform, releasePlatform))
            {
                return ImportSpecDecision.Accept();
            }

            _logger.Debug("{0} looks like a {1} release but the game is a {2} entry", localGame.Path, releasePlatform, gamePlatform);

            return ImportSpecDecision.Reject(
                ImportRejectionReason.PlatformMismatch,
                "Release platform {0} does not match this entry's platform {1}; select the {0} entry instead",
                releasePlatform,
                gamePlatform);
        }

        /// <summary>
        /// The platform a release declares, from the most to the least direct
        /// evidence: the item itself, its folder, the download, and finally the
        /// game file inside an archive. Reuses the parser's platform detection
        /// so grabs and imports agree.
        ///
        /// For each source the raw name is read before the parsed result. Not
        /// every parser shape records the platform from the full name (the
        /// console and bare-title retries parse a normalised title with the
        /// tags already stripped), so a parsed result can be Unknown, or worse,
        /// less specific than the name: "Game.NSW2-GRP.nsp" parsed as a Switch
        /// release from its extension alone once the NSW2 tag was gone, which
        /// is exactly the confusion #278 is about.
        /// </summary>
        public static PlatformFamily DetectPlatform(LocalGame localGame)
        {
            var entryName = localGame.ArchiveInspection?.EntryName;

            var sources = new (string RawName, ParsedGameInfo Parsed)[]
            {
                (Path.GetFileName(localGame.Path), localGame.FileGameInfo),
                (localGame.FolderGameInfo?.ReleaseTitle, localGame.FolderGameInfo),
                (localGame.DownloadItem?.Title, localGame.DownloadClientGameInfo),
                (entryName == null ? null : Path.GetFileName(entryName), null)
            };

            foreach (var (rawName, parsed) in sources)
            {
                var platform = string.IsNullOrWhiteSpace(rawName)
                    ? PlatformFamily.Unknown
                    : PlatformParser.ParsePlatform(rawName);

                if (platform == PlatformFamily.Unknown && parsed != null)
                {
                    platform = parsed.Platform;
                }

                if (platform != PlatformFamily.Unknown)
                {
                    return platform;
                }
            }

            return PlatformFamily.Unknown;
        }

        private static bool IsCompatible(PlatformFamily gamePlatform, PlatformFamily releasePlatform)
        {
            // Windows/Linux/macOS builds are all "PC" as far as a library entry
            // goes; the entry says which one it wants and a mismatch within the
            // family is not data loss.
            return GamePlatform.PlatformMatches(gamePlatform, releasePlatform) ||
                   (IsPcFamily(gamePlatform) && IsPcFamily(releasePlatform));
        }

        private static bool IsPcFamily(PlatformFamily platform)
        {
            return platform is PlatformFamily.PC or PlatformFamily.Linux or PlatformFamily.Mac;
        }
    }
}
