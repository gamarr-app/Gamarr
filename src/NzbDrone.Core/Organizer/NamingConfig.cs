using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Organizer
{
    public enum RenameProfile
    {
        Gamarr = 0,
        NoIntroPreserveById = 1,
        NoIntroCanonical = 2,
        SwitchOwnfoil = 3
    }

    public class NamingConfig : ModelBase
    {
        public static NamingConfig Default => new NamingConfig
        {
            RenameGames = false,
            RenameProfile = RenameProfile.Gamarr,
            ReplaceIllegalCharacters = true,
            ColonReplacementFormat = ColonReplacementFormat.Smart,
            GameFolderFormat = "{Game Title} ({Release Year})",
            StandardGameFormat = "{Game Title} ({Release Year}) {Quality Full}",
            UpdateFileFormat = string.Empty,
            DlcFileFormat = string.Empty,
        };

        public bool RenameGames { get; set; }
        public RenameProfile RenameProfile { get; set; }
        public bool ReplaceIllegalCharacters { get; set; }
        public ColonReplacementFormat ColonReplacementFormat { get; set; }
        public string StandardGameFormat { get; set; }
        public string GameFolderFormat { get; set; }

        // Optional formats for update and DLC files (#271). Blank means "name
        // it like any other game file" (StandardGameFormat), which is what
        // every install did before these existed, so the default renames
        // nothing. A non-blank format is a path relative to the Updates / DLC
        // folder of the game folder.
        public string UpdateFileFormat { get; set; }
        public string DlcFileFormat { get; set; }
    }
}
