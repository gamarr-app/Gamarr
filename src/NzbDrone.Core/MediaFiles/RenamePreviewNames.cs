using System.Collections.Generic;
using System.Linq;

namespace NzbDrone.Core.MediaFiles
{
    /// <summary>
    /// The names of a game's files as they will stand once the offered renames
    /// are applied in order: every file keeps its own name until it is given a
    /// new one.
    /// </summary>
    internal sealed class RenamePreviewNames
    {
        private readonly List<GameFile> _heldNames;

        public RenamePreviewNames(IEnumerable<GameFile> files)
        {
            _heldNames = files.ToList();
        }

        // Several files can render to one name (the format has no token that
        // tells parts of a release apart). Offering that rename would only fail
        // when it runs, so it is refused and the file left as it is.
        public bool TryTake(GameFile file, string newRelativePath)
        {
            if (GameFileDestinations.IsHeldByAnotherFile(_heldNames, file, newRelativePath))
            {
                return false;
            }

            _heldNames.Remove(file);
            _heldNames.Add(new GameFile { Id = file.Id, RelativePath = newRelativePath });

            return true;
        }
    }
}
