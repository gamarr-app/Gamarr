using System.Collections.Generic;
using System.Text.Json.Serialization;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.Parser.Model
{
    public class RemoteGame
    {
        public ReleaseInfo Release { get; set; }
        public ParsedGameInfo ParsedGameInfo { get; set; }
        public List<CustomFormat> CustomFormats { get; set; }
        public int CustomFormatScore { get; set; }
        public GameMatchType GameMatchType { get; set; }
        public Game Game { get; set; }

        // Per-component quality profile (#149): set when the release matches
        // a component slot that overrides the game's profile; null means the
        // game-wide profile applies.
        public Profiles.Qualities.QualityProfile ComponentQualityProfile { get; set; }

        public Profiles.Qualities.QualityProfile EffectiveQualityProfile => ComponentQualityProfile ?? Game?.QualityProfile;

        // Set when the release came out of a component's own search: the grab
        // is for that slot, whatever the release title happens to say (#275).
        public int? ComponentId { get; set; }

        public bool GameRequested { get; set; }
        public bool DownloadAllowed { get; set; }
        public TorrentSeedConfiguration SeedConfiguration { get; set; }
        public List<Language> Languages { get; set; }
        public ReleaseSourceType ReleaseSource { get; set; }

        // An indexer that is blocked after failures cannot serve the .torrent/.nzb a normal grab
        // fetches back from it, so the decision engine and the grab itself both refuse to try.
        // That says nothing about two kinds of release: a magnet-only one is handed straight to
        // the download client, and a pushed one carries a download location the caller chose
        // rather than one the indexer handed Gamarr, so a push is also the manual route round an
        // indexer that is failing. Both gates have to agree on this or one of them blocks a grab
        // the other lets through, so the test lives here.
        [JsonIgnore]
        public bool IgnoresIndexerStatus => ReleaseSource == ReleaseSourceType.ReleasePush || Release?.IsMagnetOnly == true;

        public RemoteGame()
        {
            CustomFormats = new List<CustomFormat>();
            Languages = new List<Language>();
        }

        public override string ToString()
        {
            return Release.Title;
        }
    }

    public enum ReleaseSourceType
    {
        Unknown = 0,
        Rss = 1,
        Search = 2,
        UserInvokedSearch = 3,
        InteractiveSearch = 4,
        ReleasePush = 5
    }
}
