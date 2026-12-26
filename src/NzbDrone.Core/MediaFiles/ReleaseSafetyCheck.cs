using System;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.VirusScanning;

namespace NzbDrone.Core.MediaFiles
{
    public interface IReleaseSafetyCheck
    {
        /// <summary>
        /// Why the files of a release folder look like malware or like another
        /// release than they claim to be, or null when they do not.
        /// </summary>
        ImportRejection CheckStructure(string folder, string releaseGroup, string releaseName);

        /// <summary>
        /// Scan a release folder, quarantining it when it is infected and that is
        /// enabled. Null when it may be imported: it is clean, or there is no
        /// scanner.
        /// </summary>
        ImportRejection ScanForViruses(string folder, string releaseName);
    }

    public class ReleaseSafetyCheck : IReleaseSafetyCheck
    {
        private readonly IReleaseStructureValidator _releaseStructureValidator;
        private readonly IVirusScannerService _virusScanner;
        private readonly IConfigService _config;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly Logger _logger;

        public ReleaseSafetyCheck(IReleaseStructureValidator releaseStructureValidator,
                                  IVirusScannerService virusScanner,
                                  IConfigService config,
                                  IDiskProvider diskProvider,
                                  IDiskTransferService diskTransferService,
                                  Logger logger)
        {
            _releaseStructureValidator = releaseStructureValidator;
            _virusScanner = virusScanner;
            _config = config;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _logger = logger;
        }

        public ImportRejection CheckStructure(string folder, string releaseGroup, string releaseName)
        {
            // Validate release structure to detect potentially malicious releases
            var structureValidation = _releaseStructureValidator.ValidateReleaseStructure(folder, releaseGroup, releaseName);

            if (structureValidation.SuspiciousFiles.Any())
            {
                _logger.Warn("Suspicious files found in release '{0}': {1}", releaseName, string.Join(", ", structureValidation.SuspiciousFiles));
                return new ImportRejection(ImportRejectionReason.SuspiciousReleaseStructure,
                    $"Caution: Found suspicious files that may be malware: {string.Join(", ", structureValidation.SuspiciousFiles.Take(3))}");
            }

            if (structureValidation.IsInstallerOnlyPayload)
            {
                _logger.Warn("Installer-only payload for release '{0}': {1}", releaseName, structureValidation.Message);
                return new ImportRejection(ImportRejectionReason.InstallerOnlyPayload,
                    $"Caution: {structureValidation.Message}");
            }

            if (!structureValidation.IsValid && structureValidation.Confidence == ReleaseStructureConfidence.High)
            {
                _logger.Warn("Release structure mismatch for '{0}': {1}", releaseName, structureValidation.Message);
                return new ImportRejection(ImportRejectionReason.ReleaseGroupMismatch,
                    $"Caution: {structureValidation.Message}");
            }

            if (structureValidation.DetectedGroup != null)
            {
                _logger.Debug("Release structure validated as {0}", structureValidation.DetectedGroup);
            }

            return null;
        }

        public ImportRejection ScanForViruses(string folder, string releaseName)
        {
            if (!_virusScanner.IsAvailable)
            {
                return null;
            }

            var scanResult = _virusScanner.ScanPath(folder);

            // Fail closed: scanning is enabled and the scanner is present, so
            // an errored scan (missing virus DB, I/O failure) must not import
            // as if it were clean. The import retries on the next processing
            // pass once scanning works again.
            if (!scanResult.ScanCompleted)
            {
                _logger.Warn("Virus scan did not complete for release '{0}': {1}", releaseName, scanResult.ErrorMessage ?? "unknown error");

                return new ImportRejection(ImportRejectionReason.VirusScanFailed,
                    $"Virus scan could not be completed: {scanResult.ErrorMessage ?? "unknown error"}");
            }

            if (scanResult.ScanCompleted && !scanResult.IsClean)
            {
                var infectedFiles = string.Join(", ", scanResult.InfectedFiles.Select(f => $"{Path.GetFileName(f.FilePath)} ({f.ThreatName})").Take(3));
                _logger.Error("Virus detected in release '{0}': {1}", releaseName, infectedFiles);

                if (_config.QuarantineInfectedFiles && _config.QuarantineFolder.IsNotNullOrWhiteSpace())
                {
                    QuarantineFolder(folder, releaseName);
                }

                return new ImportRejection(ImportRejectionReason.VirusDetected,
                    $"Virus detected: {infectedFiles}");
            }

            return null;
        }

        private void QuarantineFolder(string sourcePath, string releaseName)
        {
            try
            {
                var quarantineFolder = _config.QuarantineFolder;
                var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
                var quarantinePath = Path.Combine(quarantineFolder, $"{releaseName}_{timestamp}");

                _logger.Info("Quarantining infected folder from {0} to {1}", sourcePath, quarantinePath);

                if (!_diskProvider.FolderExists(quarantineFolder))
                {
                    _diskProvider.CreateFolder(quarantineFolder);
                }

                // The download folder and the quarantine folder are routinely on
                // different mounts — in the Docker image they are two separate
                // volumes — and a plain MoveFolder is a rename, which fails there
                // with "Cross-device link" and leaves the infected release sitting
                // in the download folder. TransferFolder compares the mounts and
                // falls back to copy-then-delete when they differ.
                _diskTransferService.TransferFolder(sourcePath, quarantinePath, TransferMode.Move);
                _logger.Info("Successfully quarantined infected folder to {0}", quarantinePath);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to quarantine infected folder {0}", sourcePath);
            }
        }
    }
}
