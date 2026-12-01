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
        /// The platform a release declares, from the most to the least specific
        /// name we have: the item's own name, its folder, the download's title,
        /// and finally the raw names themselves and the game file inside an
        /// archive. Reuses the parser's
        /// platform detection so grabs and imports agree.
        /// </summary>
        public static PlatformFamily DetectPlatform(LocalGame localGame)
        {
            foreach (var info in new[] { localGame.FileGameInfo, localGame.FolderGameInfo, localGame.DownloadClientGameInfo })
            {
                if (info != null && info.Platform != PlatformFamily.Unknown)
                {
                    return info.Platform;
                }
            }

            // Not every parser shape records the platform (the console and
            // bare-title retries parse a normalised title with the tags already
            // stripped), so a name that parsed fine can still carry an Unknown
            // platform. Read the raw names directly as well.
            var entryName = localGame.ArchiveInspection?.EntryName;
            var rawNames = new[]
            {
                Path.GetFileName(localGame.Path),
                localGame.DownloadItem?.Title,
                entryName == null ? null : Path.GetFileName(entryName)
            };

            foreach (var name in rawNames)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var platform = PlatformParser.ParsePlatform(name);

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
