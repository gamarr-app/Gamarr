using System.Collections.Generic;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class UpgradeDiskSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly UpgradableSpecification _upgradableSpecification;
        private readonly ICustomFormatCalculationService _formatService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IGameComponentService _componentService;
        private readonly Logger _logger;

        public UpgradeDiskSpecification(UpgradableSpecification upgradableSpecification,
                                        ICustomFormatCalculationService formatService,
                                        IMediaFileService mediaFileService,
                                        IGameComponentService componentService,
                                        Logger logger)
        {
            _upgradableSpecification = upgradableSpecification;
            _formatService = formatService;
            _mediaFileService = mediaFileService;
            _componentService = componentService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            var qualityProfile = subject.EffectiveQualityProfile;

            var contentType = subject.ParsedGameInfo?.ContentType ?? ReleaseContentType.Unknown;

            // DLC and updates fill their own slot and are never compared with the
            // base file (#149, #203).
            if (contentType.OccupiesDlcSlot())
            {
                return ComponentDiskCheck.EvaluateDlc(subject, _mediaFileService.GetFilesByGame(subject.Game.Id));
            }

            if (contentType.OccupiesUpdateSlot(subject.ParsedGameInfo?.Quality))
            {
                return ComponentDiskCheck.EvaluateUpdate(subject, _componentService.GetByGame(subject.Game.Id), _mediaFileService.GetFilesByGame(subject.Game.Id), _logger);
            }

            var file = GameFileUnit.BaseFile(subject.Game, _mediaFileService);

            if (file == null)
            {
                _logger.Debug("File is no longer available, skipping this file.");
                return DownloadSpecDecision.Accept();
            }

            file.Game = subject.Game;

            var customFormats = _formatService.ParseCustomFormat(file);

            // Updates import beside the base, so the base's own version can be far
            // behind what is on disk. Every version comparison here uses this one.
            var versionOnDisk = GameFileUnit.HighestVersion(_mediaFileService.GetFilesByGame(subject.Game.Id) ?? new List<GameFile>(), file.GameVersion);

            _logger.Debug("Comparing file quality with report. Existing file is {0} [{1}].", file.Quality, customFormats.ConcatToString());

            if (!_upgradableSpecification.CutoffNotMet(qualityProfile,
                    file.Quality,
                    _formatService.ParseCustomFormat(file),
                    subject.ParsedGameInfo.Quality))
            {
                // Cutoff is met, but still check if it's a version upgrade
                if (_upgradableSpecification.IsVersionUpgrade(subject.Game, versionOnDisk, subject.ParsedGameInfo.GameVersion))
                {
                    _logger.Debug(
                        "Cutoff met, but new release has newer game version {0} vs {1}, accepting",
                        subject.ParsedGameInfo.GameVersion,
                        versionOnDisk);
                }
                else
                {
                    _logger.Debug("Cutoff already met, rejecting.");

                    var cutoff = qualityProfile.UpgradeAllowed ? qualityProfile.Cutoff : qualityProfile.FirststAllowedQuality().Id;
                    var qualityCutoff = qualityProfile.Items[qualityProfile.GetIndex(cutoff).Index];

                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCutoffMet, "Existing file meets cutoff: {0} [{1}]", qualityCutoff, customFormats.ConcatToString());
                }
            }

            var upgradeableRejectReason = _upgradableSpecification.IsUpgradable(qualityProfile,
                file.Quality,
                customFormats,
                subject.ParsedGameInfo.Quality,
                subject.CustomFormats);

            // A newer game version is worth having whatever else the profile makes of
            // the release, unless the profile does not allow upgrades at all.
            if (upgradeableRejectReason != UpgradeableRejectReason.None &&
                upgradeableRejectReason != UpgradeableRejectReason.UpgradesNotAllowed &&
                _upgradableSpecification.IsVersionUpgrade(subject.Game, versionOnDisk, subject.ParsedGameInfo.GameVersion))
            {
                _logger.Debug(
                    "New release has newer game version {0} vs {1}, accepting despite {2}",
                    subject.ParsedGameInfo.GameVersion,
                    versionOnDisk,
                    upgradeableRejectReason);
                return DownloadSpecDecision.Accept();
            }

            switch (upgradeableRejectReason)
            {
                case UpgradeableRejectReason.None:
                    return DownloadSpecDecision.Accept();

                case UpgradeableRejectReason.BetterQuality:
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskHigherPreference, "Existing file on disk is of equal or higher preference: {0}", file.Quality);

                case UpgradeableRejectReason.BetterRevision:
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskHigherRevision, "Existing file on disk is of equal or higher revision: {0}", file.Quality.Revision);

                case UpgradeableRejectReason.QualityCutoff:
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCutoffMet, "Existing file on disk meets quality cutoff: {0}", qualityProfile.Items[qualityProfile.GetIndex(qualityProfile.Cutoff).Index]);

                case UpgradeableRejectReason.CustomFormatCutoff:
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCustomFormatCutoffMet, "Existing file on disk meets Custom Format cutoff: {0}", qualityProfile.CutoffFormatScore);

                case UpgradeableRejectReason.CustomFormatScore:
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCustomFormatScore, "Existing file on disk has a equal or higher Custom Format score: {0}", qualityProfile.CalculateCustomFormatScore(customFormats));

                case UpgradeableRejectReason.MinCustomFormatScore:
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCustomFormatScoreIncrement, "Existing file on disk has Custom Format score within Custom Format score increment: {0}", qualityProfile.MinUpgradeFormatScore);

                case UpgradeableRejectReason.UpgradesNotAllowed:
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskUpgradesNotAllowed, "Existing file on disk and Quality Profile '{0}' does not allow upgrades", qualityProfile.Name);
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
