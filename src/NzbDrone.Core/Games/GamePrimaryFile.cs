using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.Games
{
    internal static class GamePrimaryFile
    {
        // Base imports (the game folder itself is the file) always
        // become the primary file. Subfolder units (Updates/<version>,
        // imported alongside the base) only claim primary when the game has
        // no file yet — an update must not displace the base game.
        //
        // The current primary is taken from the stored row rather than the
        // attached Game: an upgrade deletes the file it replaces first, and
        // that delete already cleared GameFileId on the row while the copy
        // the importer carries still points at the deleted file. Trusting
        // the stale copy makes a plain replacement look like an alongside
        // import, leaving the game with no primary file at all.
        public static bool IsTakenBy(GameFile added, Game game, Game stored)
        {
            var storedGameFileId = stored?.GameFileId ?? game.GameFileId;

            // An update or DLC imported before any base does not keep the pointer
            var takesOverFromAddOn = stored?.GameFile != null &&
                                     !GameFileUnit.IsBase(stored.GameFile) &&
                                     GameFileUnit.IsBase(added);

            return added.IsFolder(game) || storedGameFileId == 0 || takesOverFromAddOn;
        }
    }
}
