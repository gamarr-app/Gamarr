using System;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.RomCatalog
{
    /// <summary>
    /// What the latest ROM check found for one game file.
    /// </summary>
    public class NoIntroVerificationResult : ModelBase
    {
        public int GameFileId { get; set; }

        // Not stored: read from the game file, which can move to another entry
        // when duplicate games are merged.
        public int GameId { get; set; }
        public string RelativePath { get; set; }
        public NoIntroVerificationStatus Status { get; set; }
        public NoIntroVerificationReason Reason { get; set; }

        // The file name the matched catalog entry would have under the selected
        // rename profile. Null when nothing matched.
        public string ExpectedFileName { get; set; }

        // Another checked file matched the same catalog entry.
        public bool IsDuplicate { get; set; }
        public DateTime CheckedAt { get; set; }
    }
}
