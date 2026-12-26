using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    /// <summary>
    /// <see cref="UpgradeDiskSpecification"/> for a DLC or update release, which
    /// fills its own slot (#149) and is judged on what that slot holds, never
    /// against the base game's file.
    /// </summary>
    public static class ComponentDiskCheck
    {
        /// <summary>
        /// Comparing a DLC release against the base file's quality either wrongly
        /// rejects it (cutoff met) or wrongly grabs it as a base upgrade, so gate
        /// it on whether that DLC is already on disk.
        /// </summary>
        public static DownloadSpecDecision EvaluateDlc(RemoteGame subject, List<GameFile> gameFiles)
        {
            var dlcFolders = (gameFiles ?? new List<GameFile>())
                .Where(GameFileUnit.IsDlc)
                .Select(f => ComponentSlot.StripNonAlphanumeric(f.RelativePath))
                .ToList();

            var cleanParsedTitle = ComponentSlot.StripNonAlphanumeric(subject.ParsedGameInfo.PrimaryGameTitle);

            if (cleanParsedTitle.IsNotNullOrWhiteSpace() && dlcFolders.Any(f => f.Contains(cleanParsedTitle)))
            {
                return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCutoffMet, "DLC is already on disk");
            }

            return DownloadSpecDecision.Accept();
        }

        /// <summary>
        /// Comparing an update release against the base file compared "Update
        /// Only" against a base that is usually parsed as "Unknown" — which ranks
        /// below everything — so EVERY update release looked like a quality
        /// upgrade, including the one already on disk and every older one. Each
        /// search then re-grabbed an update that was already imported (#203).
        /// Compare against the installed update instead.
        /// </summary>
        public static DownloadSpecDecision EvaluateUpdate(RemoteGame subject, List<GameComponent> components, List<GameFile> gameFiles, Logger logger)
        {
            var installedVersion = GetInstalledUpdateVersion(components, gameFiles);

            if (installedVersion?.HasValue != true)
            {
                logger.Debug("No update is installed for this game, accepting update release");
                return DownloadSpecDecision.Accept();
            }

            var newVersion = subject.ParsedGameInfo.GameVersion;

            // An unversioned update release can never be shown to be newer than
            // what is installed, and accepting it on faith is what keeps the
            // re-grab loop running.
            if (newVersion?.HasValue != true)
            {
                return DownloadSpecDecision.Reject(
                    DownloadRejectionReason.DiskHigherVersion,
                    "Update release has no parsable version and update {0} is already installed",
                    installedVersion);
            }

            if (newVersion <= installedVersion)
            {
                return DownloadSpecDecision.Reject(
                    DownloadRejectionReason.DiskHigherVersion,
                    "Installed update is of equal or newer version: {0}",
                    installedVersion);
            }

            logger.Debug("Update release {0} is newer than the installed update {1}, accepting", newVersion, installedVersion);

            return DownloadSpecDecision.Accept();
        }

        // The version of the update already applied to the game: an update
        // component's Key is the version string it was imported under
        // ("v4.0.1") and the file linked to it carries the parsed version.
        // Either can be absent on an older database, so take the highest of
        // both rather than trusting one.
        private static GameVersion GetInstalledUpdateVersion(List<GameComponent> components, List<GameFile> gameFiles)
        {
            var updateComponents = (components ?? new List<GameComponent>()).Where(c => c.ComponentType == GameComponentType.Update).ToList();

            var versions = updateComponents.Select(c => GameVersion.Parse(c.Key))
                                           .Where(v => v.HasValue)
                                           .ToList();

            var updateComponentIds = updateComponents.Select(c => c.Id).ToHashSet();

            versions.AddRange((gameFiles ?? new List<GameFile>()).Where(f => updateComponentIds.Contains(f.ComponentId) || GameFileUnit.IsUpdate(f))
                                                                 .Select(f => f.GameVersion)
                                                                 .Where(v => v?.HasValue == true));

            return versions.OrderByDescending(v => v).FirstOrDefault();
        }
    }
}
