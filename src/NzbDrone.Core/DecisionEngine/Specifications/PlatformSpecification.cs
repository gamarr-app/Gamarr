using System.Linq;
using NLog;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class PlatformSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        // Console platforms that should be rejected by default for PC games
        private static readonly PlatformFamily[] ConsolePlatforms =
        {
            PlatformFamily.PlayStation,
            PlatformFamily.SonyPS5,
            PlatformFamily.SonyPS4,
            PlatformFamily.Xbox,
            PlatformFamily.Nintendo,
            PlatformFamily.NintendoSwitch,
            PlatformFamily.NintendoSwitch2,
            PlatformFamily.NintendoWiiU,
            PlatformFamily.NintendoWii,
            PlatformFamily.Nintendo3DS,
            PlatformFamily.NintendoDS,
            PlatformFamily.NintendoGBA,
            PlatformFamily.NintendoGB,
            PlatformFamily.NintendoGBC,
            PlatformFamily.Sega,
            PlatformFamily.Atari,
            PlatformFamily.Mobile
        };

        public PlatformSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            var preferredPlatforms = subject.EffectiveQualityProfile.PreferredPlatforms;
            var releasePlatform = subject.ParsedGameInfo.Platform;

            // Per-entry platform (#150) takes precedence over profile
            // preferences: a PS4 entry only accepts PS4-tagged releases, etc.
            // PC-family entries accept untagged releases (scene PC releases
            // rarely carry a platform token); console entries require an
            // explicit tag since console releases always declare one, except
            // when the release was pushed (see below).
            var gamePlatform = subject.Game.Platform;

            if (gamePlatform != PlatformFamily.Unknown)
            {
                if (GamePlatform.PlatformMatches(gamePlatform, releasePlatform))
                {
                    return DownloadSpecDecision.Accept();
                }

                if (releasePlatform == PlatformFamily.Unknown)
                {
                    if (GamePlatform.IsPcFamily(gamePlatform))
                    {
                        return DownloadSpecDecision.Accept();
                    }

                    // A pushed release was handed to us on purpose, and the entry it matched
                    // already carries the platform that add/import resolved (explicit, then the
                    // platform root folder, then the metadata's single platform). A release that
                    // names no platform of its own therefore takes the entry's, instead of being
                    // refused for lacking a tag no pusher is obliged to add. This only fills in a
                    // missing platform: a release that names a different one is still rejected
                    // below, and an entry that is platform-agnostic (Unknown, as a multi-platform
                    // title stays) never reaches this branch, so nothing is guessed for it. Search
                    // and RSS results stay strict, since an untagged hit there is as likely to be
                    // a PC release as the console one wanted.
                    if (information.PushedRelease)
                    {
                        _logger.Debug("Pushed release names no platform, taking this entry's platform {0}.", gamePlatform);

                        return DownloadSpecDecision.Accept();
                    }
                }

                _logger.Debug("Release platform {0} does not match this entry's platform {1}, rejecting.", releasePlatform, gamePlatform);

                return DownloadSpecDecision.Reject(
                    DownloadRejectionReason.WantedPlatform,
                    "Release platform {0} does not match this entry's platform {1}",
                    releasePlatform,
                    gamePlatform);
            }

            // If platform preferences are set, use them
            if (preferredPlatforms != null && preferredPlatforms.Any())
            {
                if (releasePlatform == PlatformFamily.Unknown)
                {
                    _logger.Debug("Release platform is unknown, accepting release.");
                    return DownloadSpecDecision.Accept();
                }

                if (preferredPlatforms.Any(platform => GamePlatform.PlatformMatches(platform, releasePlatform)))
                {
                    _logger.Debug("Release platform {0} matches preferred platforms, accepting.", releasePlatform);
                    return DownloadSpecDecision.Accept();
                }

                _logger.Debug("Release platform {0} is not in preferred platforms [{1}], rejecting.",
                    releasePlatform,
                    string.Join(", ", preferredPlatforms));

                return DownloadSpecDecision.Reject(
                    DownloadRejectionReason.WantedPlatform,
                    "Release platform {0} is not wanted, wanted [{1}]",
                    releasePlatform,
                    string.Join(", ", preferredPlatforms));
            }

            // No platform preferences set - reject known console platforms by default
            if (ConsolePlatforms.Contains(releasePlatform))
            {
                _logger.Debug("Release platform {0} is a console platform, rejecting (no platform preferences set, defaulting to PC).",
                    releasePlatform);

                return DownloadSpecDecision.Reject(
                    DownloadRejectionReason.WantedPlatform,
                    "Release platform {0} is a console platform (PS/Xbox/Nintendo/etc), not compatible with PC",
                    releasePlatform);
            }

            _logger.Debug("Release platform {0} is acceptable (PC-compatible or unknown).", releasePlatform);
            return DownloadSpecDecision.Accept();
        }
    }
}
