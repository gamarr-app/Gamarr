using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    public class NotExecutableSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public NotExecutableSpecification(Logger logger)
        {
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            var path = localGame?.Path;

            // A .pkg is a PlayStation package, and otherwise a macOS installer:
            // alone, it gets no more benefit of the doubt than a lone setup.exe.
            if (ConsolePackages.IsPackage(path) && !localGame.OtherVideoFiles && localGame.Game != null && !IsForPlayStation(localGame))
            {
                _logger.Debug("[{0}] is the only file in this release and is an installer package", path);

                return ImportSpecDecision.Reject(
                    ImportRejectionReason.InstallerOnlyPayload,
                    "Caution: Payload contains only an installer package ('{0}') and the game is not a PlayStation game",
                    ConsolePackages.Extension);
            }

            if (path.IsNullOrWhiteSpace() || !ExecutablePayloads.IsUnsafeExecutable(path))
            {
                return ImportSpecDecision.Accept();
            }

            var extension = ExecutablePayloads.GetEffectiveExtension(path);

            // A content extension in front of an executable one is never
            // innocent — "Show.S01E01.mkv.exe" is a Windows binary. This is
            // checked first because .exe/.msi are otherwise allowed below.
            if (ExecutablePayloads.IsMasqueradedExecutable(path))
            {
                _logger.Debug("[{0}] hides an executable behind a content extension", path);

                return ImportSpecDecision.Reject(
                    ImportRejectionReason.ExecutableFile,
                    "Caution: Found executable disguised as a content file: '{0}'",
                    extension);
            }

            // .exe/.msi/.msix/.appx are legitimate PC payloads ONLY when they
            // ship alongside real game content — a FitGirl/DODI/ElAmigos
            // repack's setup.exe sits next to .bin/.dat files. LocalGame.
            // OtherVideoFiles already records whether this import batch holds
            // other game files alongside this one (set once, upstream in
            // ImportDecisionMaker, from the files already being imported — no
            // extra disk walk here). When this file is alone, the payload is
            // nothing but an installer and gets no benefit of the doubt: a
            // 2026-10-26 incident shipped a trojan .msi exactly this way,
            // under a bare game title with no release-group token to catch it
            // on.
            if (!localGame.OtherVideoFiles && ExecutablePayloads.WindowsInstallerExtensions.Contains(extension))
            {
                _logger.Debug("[{0}] is the only file in this release and is a Windows installer", path);

                return ImportSpecDecision.Reject(
                    ImportRejectionReason.InstallerOnlyPayload,
                    "Caution: Payload contains only a Windows installer ('{0}') with no other game content",
                    extension);
            }

            // .exe and .msi are legitimate game payloads (repack and GOG
            // installers ship them, see MediaFileExtensions), so they survive
            // the check above. Everything else on the unsafe list — .scr, .com,
            // .js, .jar, .bat, .ps1 and friends — is never a game file.
            if (!MediaFileExtensions.IsGameFileExtension(extension))
            {
                _logger.Debug("[{0}] is an executable, not a game file", path);

                return ImportSpecDecision.Reject(
                    ImportRejectionReason.ExecutableFile,
                    "Caution: Found executable file with extension: '{0}'",
                    extension);
            }

            return ImportSpecDecision.Accept();
        }

        // An entry with no platform goes by what the release names say.
        private static bool IsForPlayStation(LocalGame localGame)
        {
            if (localGame.Game.Platform != PlatformFamily.Unknown)
            {
                return ConsolePackages.AppliesTo(localGame.Game);
            }

            return new[] { localGame.FileGameInfo, localGame.DownloadClientGameInfo, localGame.FolderGameInfo }
                .Any(info => info != null && GamePlatform.IsPlayStationFamily(info.Platform));
        }
    }
}
