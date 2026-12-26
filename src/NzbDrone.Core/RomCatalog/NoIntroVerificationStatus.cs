namespace NzbDrone.Core.RomCatalog
{
    public enum NoIntroVerificationStatus
    {
        Verified = 0,
        NameMismatch = 1,
        Unknown = 2,
        BadDump = 3,

        // Nothing could be compared with the catalogs; the reason says why. It
        // says nothing about whether the dump is good.
        NotChecked = 4
    }

    public enum NoIntroVerificationReason
    {
        None = 0,

        // Unknown, but the file carries the name of a catalog entry: the usual
        // shape of a modified, trimmed or damaged dump.
        ContentsDiffer = 1,

        // The rest explain NotChecked.
        Folder = 2,
        Missing = 3,
        Unreadable = 4,
        BadArchive = 5,
        MultipleFiles = 6,
        UnsupportedArchive = 7,
        UnsupportedFileType = 8,
        DiscImage = 9
    }
}
