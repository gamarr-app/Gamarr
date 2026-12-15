namespace NzbDrone.Core.MediaFiles.GameImport
{
    /// <summary>
    /// What a loose file is to the other files imported for the same game in
    /// one manual import. A multi-file release (a .exe with its .bin parts, a
    /// .cue with its .bin) is selected as separate files, and no naming format
    /// can give the parts different names: the format has no part token, so they
    /// all rendered the same name and each import replaced the one before.
    /// Members of a set keep their own file names, which also keeps a
    /// .cue sheet pointing at its .bin.
    /// </summary>
    public enum ImportSetRole
    {
        /// <summary>The file is imported on its own (the default).</summary>
        None = 0,

        /// <summary>
        /// The first file of a set: it replaces the game's existing base like any
        /// other base import, but keeps its own name.
        /// </summary>
        Lead = 1,

        /// <summary>
        /// Any further file of the set: it lands next to the lead and never
        /// replaces anything.
        /// </summary>
        Member = 2
    }
}
