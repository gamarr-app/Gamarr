using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaCover;

namespace Gamarr.Api.V3.Games
{
    public class GamePlatformResource
    {
        public string Name { get; set; }
        public string Abbreviation { get; set; }
        public PlatformFamily Family { get; set; }
    }

    /// <summary>
    /// Reference to a DLC with ID and name
    /// </summary>
    public class DlcReferenceResource
    {
        public int Id { get; set; }
        public string Name { get; set; }
    }

    /// <summary>
    /// Lightweight summary of a game for parent/DLC references
    /// </summary>
    public class GameSummaryResource
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public int SteamAppId { get; set; }
        public int IgdbId { get; set; }
        public string TitleSlug { get; set; }
        public List<MediaCover> Images { get; set; }
    }

    // What GameResourceMapper maps that Radarr's MovieResourceMapper has no counterpart for
    internal static class GameDetailResourceMapper
    {
        public static List<GamePlatformResource> ToResource(this List<GamePlatform> platforms)
        {
            return platforms?.Select(p => new GamePlatformResource
            {
                Name = p.Name,
                Abbreviation = p.Abbreviation,
                Family = p.Family
            }).ToList() ?? new List<GamePlatformResource>();
        }

        public static List<DlcReferenceResource> ToResource(this List<DlcReference> references)
        {
            return references?.Select(d => new DlcReferenceResource
            {
                Id = d.Id,
                Name = d.Name
            }).ToList() ?? new List<DlcReferenceResource>();
        }

        public static List<DlcReference> ToModel(this List<DlcReferenceResource> references)
        {
            return references?.Select(d => new DlcReference(d.Id, d.Name)).ToList() ?? new List<DlcReference>();
        }

        public static string ToTitleSlug(this Game model)
        {
            // Platformed entries share their source ids with their
            // siblings (#150), so the slug carries the platform — details
            // routing is slug-based and a duplicate slug would make every
            // sibling but the first unreachable.
            return (model.SteamAppId > 0 ? model.SteamAppId.ToString() :
                    model.IgdbId > 0 ? model.IgdbId.ToString() :
                    model.RawgId > 0 ? $"rawg-{model.RawgId}" :
                    model.Id.ToString()) +
                   (model.Platform != PlatformFamily.Unknown ? $"-{model.Platform.ToString().ToLowerInvariant()}" : string.Empty);
        }
    }
}
