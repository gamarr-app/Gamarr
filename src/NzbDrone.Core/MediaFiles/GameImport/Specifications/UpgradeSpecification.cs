using System.Collections.Generic;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    public class UpgradeSpecification : IImportDecisionEngineSpecification
    {
        private readonly IConfigService _configService;
        private readonly ICustomFormatCalculationService _formatService;
        private readonly IUpgradableSpecification _upgradableSpecification;
        private readonly IMediaFileService _mediaFileService;
        private readonly IGameComponentService _componentService;
        private readonly Logger _logger;

        public UpgradeSpecification(IConfigService configService,
                                    ICustomFormatCalculationService formatService,
                                    IUpgradableSpecification upgradableSpecification,
                                    IMediaFileService mediaFileService,
                                    IGameComponentService componentService,
                                    Logger logger)
        {
            _configService = configService;
            _formatService = formatService;
            _upgradableSpecification = upgradableSpecification;
            _mediaFileService = mediaFileService;
            _componentService = componentService;
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localGame, DownloadClientItem downloadClientItem)
        {
            var downloadPropersAndRepacks = _configService.DownloadPropersAndRepacks;
            var qualityProfile = localGame.Game.QualityProfile;
            var qualityComparer = new QualityModelComparer(qualityProfile);

            // A DLC-only, season-pass or update release does not replace the
            // base game — the mover imports it alongside into its own typed
            // subfolder (UpgradeMediaFileService, #149 phase 0). Falling through
            // to the base-file comparison below is what left these downloads at
            // importPending forever: a DLC folder parses as "Unknown v1" while
            // the base on disk is often a PROPER (v2), so every component
            // release read as a revision downgrade OF THE GAME (#204). Compare
            // against the file already in the slot this release would fill
            // instead, which is the import-side analog of the DlcOnly/SeasonPass
            // and UpdateOnly branches in UpgradeDiskSpecification (#203).
            if (localGame.IsComponentRelease)
            {
                var installed = ComponentSlot.FindInstalledFile(localGame,
                    _mediaFileService.GetFilesByGame(localGame.Game.Id),
                    () => _componentService.GetByGame(localGame.Game.Id));

                return ComponentUpgrade.Evaluate(localGame, installed, qualityComparer, downloadPropersAndRepacks, _logger);
            }

            if (localGame.Game.GameFileId > 0)
            {
                var gameFile = GameFileUnit.BaseFile(localGame.Game, _mediaFileService);

                if (gameFile == null)
                {
                    _logger.Trace("No base game file in the DB to compare with. GameId: {0} GameFileId: {1}", localGame.Game.Id, localGame.Game.GameFileId);

                    return ImportSpecDecision.Accept();
                }

                var qualityCompare = qualityComparer.Compare(localGame.Quality.Quality, gameFile.Quality.Quality);

                var newVersion = localGame.GameVersion;
                var existingVersion = GameFileUnit.HighestVersion(_mediaFileService.GetFilesByGame(localGame.Game.Id) ?? new List<GameFile>(), gameFile.GameVersion);

                if (qualityCompare < 0)
                {
                    // Quality is lower, but check if it's a version upgrade
                    if (_upgradableSpecification.IsVersionUpgrade(localGame.Game, existingVersion, newVersion))
                    {
                        _logger.Debug("New file has newer game version {0} vs {1}, accepting despite lower quality", newVersion, existingVersion);
                    }
                    else
                    {
                        _logger.Debug("This file isn't a quality upgrade for game. Existing quality: {0}. New Quality {1}. Skipping {2}", CleanseLogMessage.SanitizeLogParam(gameFile.Quality.Quality?.ToString()), CleanseLogMessage.SanitizeLogParam(localGame.Quality.Quality?.ToString()), CleanseLogMessage.SanitizeLogParam(localGame.Path));
                        return ImportSpecDecision.Reject(ImportRejectionReason.NotQualityUpgrade, "Not an upgrade for existing game file. Existing quality: {0}. New Quality {1}.", gameFile.Quality.Quality, localGame.Quality.Quality);
                    }
                }

                // Same quality, propers/repacks are preferred and it is not a revision update. Reject revision downgrade.

                if (qualityCompare == 0 &&
                    downloadPropersAndRepacks != ProperDownloadTypes.DoNotPrefer &&
                    localGame.Quality.Revision.CompareTo(gameFile.Quality.Revision) < 0)
                {
                    // Revision is lower, but check if it's a version upgrade
                    if (_upgradableSpecification.IsVersionUpgrade(localGame.Game, existingVersion, newVersion))
                    {
                        _logger.Debug("New file has newer game version {0} vs {1}, accepting despite lower revision", newVersion, existingVersion);
                    }
                    else
                    {
                        _logger.Debug("This file isn't a quality revision upgrade for game. Skipping {0}", localGame.Path);
                        return ImportSpecDecision.Reject(ImportRejectionReason.NotRevisionUpgrade, "Not a quality revision upgrade for existing game file(s)");
                    }
                }

                gameFile.Game = localGame.Game;
                var currentCustomFormats = _formatService.ParseCustomFormat(gameFile);
                var currentFormatScore = qualityProfile.CalculateCustomFormatScore(currentCustomFormats);
                var newCustomFormats = localGame.CustomFormats;
                var newFormatScore = localGame.CustomFormatScore;

                if (qualityCompare == 0 && newFormatScore < currentFormatScore)
                {
                    // Custom format score is lower, but check if it's a version upgrade
                    if (_upgradableSpecification.IsVersionUpgrade(localGame.Game, existingVersion, newVersion))
                    {
                        _logger.Debug("New file has newer game version {0} vs {1}, accepting despite lower custom format score", newVersion, existingVersion);
                    }
                    else
                    {
                        _logger.Debug("New item's custom formats [{0}] ({1}) do not improve on [{2}] ({3}), skipping",
                            newCustomFormats != null ? newCustomFormats.ConcatToString() : "",
                            newFormatScore,
                            currentCustomFormats != null ? currentCustomFormats.ConcatToString() : "",
                            currentFormatScore);

                        return ImportSpecDecision.Reject(ImportRejectionReason.NotCustomFormatUpgrade,
                            "Not a Custom Format upgrade for existing game file(s). New: [{0}] ({1}) do not improve on Existing: [{2}] ({3})",
                            newCustomFormats != null ? newCustomFormats.ConcatToString() : "",
                            newFormatScore,
                            currentCustomFormats != null ? currentCustomFormats.ConcatToString() : "",
                            currentFormatScore);
                    }
                }

                _logger.Debug("New item's custom formats [{0}] ({1}) do improve on [{2}] ({3}), accepting",
                    newCustomFormats != null ? newCustomFormats.ConcatToString() : "",
                    newFormatScore,
                    currentCustomFormats != null ? currentCustomFormats.ConcatToString() : "",
                    currentFormatScore);
            }

            return ImportSpecDecision.Accept();
        }
    }
}
