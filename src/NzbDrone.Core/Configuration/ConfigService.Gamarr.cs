namespace NzbDrone.Core.Configuration
{
    // Settings Radarr does not have. Kept apart so that its settings can be patched in.
    public partial class ConfigService
    {
        public bool RecycleBinEnabled
        {
            get { return GetValueBoolean("RecycleBinEnabled", true); }
            set { SetValue("RecycleBinEnabled", value); }
        }

        // IGDB API Settings
        // TODO: Add UI for configuring these in Settings -> General -> Metadata
        public string IgdbClientId
        {
            get { return GetValue("IgdbClientId", string.Empty); }
            set { SetValue("IgdbClientId", value); }
        }

        public string IgdbClientSecret
        {
            get { return GetValue("IgdbClientSecret", string.Empty); }
            set { SetValue("IgdbClientSecret", value); }
        }

        // RAWG API Settings
        public string RawgApiKey
        {
            get { return GetValue("RawgApiKey", string.Empty); }
            set { SetValue("RawgApiKey", value); }
        }

        // Update components retained per game (#149): newest N update folders
        // are kept when a new one imports; 0 keeps everything.
        public int UpdateRetentionCount
        {
            get { return GetValueInt("UpdateRetentionCount", 3); }

            set { SetValue("UpdateRetentionCount", value); }
        }

        public bool UpdateRetentionKeepOnePerMajor
        {
            get { return GetValueBoolean("UpdateRetentionKeepOnePerMajor", true); }

            set { SetValue("UpdateRetentionKeepOnePerMajor", value); }
        }

        public bool UpgradeGameVersions
        {
            get { return GetValueBoolean("UpgradeGameVersions", true); }

            set { SetValue("UpgradeGameVersions", value); }
        }

        public string UserIgnoredExtensions
        {
            get { return GetValue("UserIgnoredExtensions", string.Empty); }

            set { SetValue("UserIgnoredExtensions", value); }
        }

        public bool VirusScanEnabled
        {
            get { return GetValueBoolean("VirusScanEnabled", true); }

            set { SetValue("VirusScanEnabled", value); }
        }

        public string VirusScannerPath
        {
            get { return GetValue("VirusScannerPath", string.Empty); }

            set { SetValue("VirusScannerPath", value); }
        }

        public string VirusScannerArguments
        {
            get { return GetValue("VirusScannerArguments", string.Empty); }

            set { SetValue("VirusScannerArguments", value); }
        }

        public bool QuarantineInfectedFiles
        {
            get { return GetValueBoolean("QuarantineInfectedFiles", true); }

            set { SetValue("QuarantineInfectedFiles", value); }
        }

        public string QuarantineFolder
        {
            get { return GetValue("QuarantineFolder", string.Empty); }

            set { SetValue("QuarantineFolder", value); }
        }
    }
}
