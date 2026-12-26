using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser;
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
            var parsedTitle = subject.ParsedGameInfo.PrimaryGameTitle ?? string.Empty;

            // A title that is only the game's name says nothing about which DLC
            // this is, and every DLC folder may carry that name
            var cleanParsedTitle = IsGameName(subject.Game, parsedTitle) ? string.Empty : ComponentSlot.StripNonAlphanumeric(parsedTitle);
            var cleanReleaseTitle = ComponentSlot.StripNonAlphanumeric(subject.Release?.Title ?? string.Empty);

            var onDisk = (gameFiles ?? new List<GameFile>())
                .Where(GameFileUnit.IsDlc)
                .Any(f => (cleanParsedTitle.IsNotNullOrWhiteSpace() && ComponentSlot.StripNonAlphanumeric(f.RelativePath).Contains(cleanParsedTitle)) ||
                          IsSameRelease(f, cleanReleaseTitle));

            if (onDisk)
            {
                return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCutoffMet, "DLC is already on disk");
            }

            return DownloadSpecDecision.Accept();
        }

        // One of the game's names, or part of one
        private static bool IsGameName(Game game, string title)
        {
            var cleanTitle = title.CleanGameTitle();
            var metadata = game.GameMetadata.Value;

            return new[] { metadata.Title, metadata.OriginalTitle }
                .Concat(metadata.AlternativeTitles.Select(t => t.Title))
                .Concat(metadata.Translations.Select(t => t.Title))
                .Any(name => name.IsNotNullOrWhiteSpace() && name.CleanGameTitle().Contains(cleanTitle));
        }

        // Whether the file was imported from a release of exactly this name
        private static bool IsSameRelease(GameFile file, string cleanReleaseTitle)
        {
            var unit = GameFileUnit.GetUnitName(file.RelativePath, GameFileUnit.DlcFolder);
            var extension = Path.GetExtension(unit);

            if (MediaFileExtensions.IsGameFileExtension(extension))
            {
                unit = unit.Substring(0, unit.Length - extension.Length);
            }

            return cleanReleaseTitle.IsNotNullOrWhiteSpace() &&
                   new[] { unit, file.SceneName, file.GrabTitle }
                       .Any(name => name != null && ComponentSlot.StripNonAlphanumeric(name) == cleanReleaseTitle);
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
