using Equ;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Games
{
    // How well a PC game runs on a Steam Deck (Valve's review) and on Linux
    // (ProtonDB's user reports). Null on the metadata means nobody has asked
    // yet; Unknown / None means the source was asked and has no rating.
    public class GameCompatibility : MemberwiseEquatable<GameCompatibility>, IEmbeddedDocument
    {
        // The app the ratings are for, which need not be the entry's own SteamAppId
        public int SteamAppId { get; set; }

        public SteamDeckCategory SteamDeck { get; set; }
        public ProtonDbTier ProtonDb { get; set; }
    }

    // The numbers are Valve's resolved_category values.
    public enum SteamDeckCategory
    {
        Unknown = 0,
        Unsupported = 1,
        Playable = 2,
        Verified = 3
    }

    public enum ProtonDbTier
    {
        None = 0,
        Borked = 1,
        Bronze = 2,
        Silver = 3,
        Gold = 4,
        Platinum = 5,
        Native = 6
    }
}
