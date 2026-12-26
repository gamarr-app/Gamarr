using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.RAWG.Resource;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.RAWG
{
    public static class RawgGameMapper
    {
        // A game's own page: the search fields plus everything only the detail
        // response carries
        public static GameMetadata Map(RawgGameResource resource)
        {
            var game = MapBasic(resource);

            game.OriginalTitle = resource.Name_Original;
            game.Overview = resource.Description_Raw ?? StripHtml(resource.Description);
            game.Website = resource.Website;
            game.Runtime = resource.Playtime ?? 0;
            game.Popularity = (float)(resource.Ratings_Count ?? 0);
            game.Keywords = resource.Tags?.Select(t => t.Name).ToList() ?? new List<string>();
            game.Developer = resource.Developers?.FirstOrDefault()?.Name;

            // Studio drives the "Developer" column/sort in the UI (same
            // convention as the IGDB mapper)
            game.Studio = resource.Developers?.FirstOrDefault()?.Name;
            game.Publisher = resource.Publishers?.FirstOrDefault()?.Name;
            game.Certification = resource.Esrb_Rating?.Name;
            game.LastInfoSync = DateTime.UtcNow;
            game.DigitalRelease = game.PhysicalRelease;

            if (resource.Rating.HasValue)
            {
                game.AggregatedRating = resource.Rating.Value * 20;
                game.AggregatedRatingCount = resource.Ratings_Count;
            }

            // Set Metacritic if available
            if (resource.Metacritic.HasValue)
            {
                game.Ratings ??= new Ratings();
                game.Ratings.Metacritic = new RatingChild
                {
                    Value = resource.Metacritic.Value,
                    Type = RatingType.Critic
                };
            }

            // Add screenshots
            if (resource.Short_Screenshots != null)
            {
                foreach (var screenshot in resource.Short_Screenshots.Take(5))
                {
                    game.Images.Add(new MediaCover.MediaCover
                    {
                        RemoteUrl = screenshot.Image,
                        CoverType = MediaCoverTypes.Screenshot
                    });
                }
            }

            return game;
        }

        // What a search result carries
        public static GameMetadata MapBasic(RawgGameResource resource)
        {
            if (resource == null)
            {
                return null;
            }

            var released = DateTime.TryParse(resource.Released, out var releaseDate) ? releaseDate : (DateTime?)null;

            var game = new GameMetadata
            {
                RawgId = resource.Id,
                Title = resource.Name,
                CleanTitle = resource.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(resource.Name, 0),
                Year = released?.Year ?? 0,
                PhysicalRelease = released,
                Genres = resource.Genres?.Select(g => g.Name).ToList() ?? new List<string>(),
                Platforms = MapPlatforms(resource.Platforms),
                Status = GetStatus(resource.Tba, released)
            };

            if (resource.Rating.HasValue)
            {
                game.Ratings = new Ratings
                {
                    Igdb = new RatingChild
                    {
                        Value = (decimal)(resource.Rating.Value * 20), // Convert 0-5 to 0-100
                        Votes = resource.Ratings_Count ?? 0,
                        Type = RatingType.User
                    }
                };
            }

            // Note: RAWG only has Background_Image which is landscape-oriented
            // Use it as fanart, not poster, since it will look stretched in vertical poster containers
            if (!string.IsNullOrEmpty(resource.Background_Image))
            {
                game.Images.Add(new MediaCover.MediaCover
                {
                    RemoteUrl = resource.Background_Image,
                    CoverType = MediaCoverTypes.Fanart
                });
            }

            return game;
        }

        private static List<GamePlatform> MapPlatforms(List<RawgPlatformWrapper> platforms)
        {
            if (platforms == null)
            {
                return new List<GamePlatform>();
            }

            return platforms
                .Where(p => p.Platform != null)
                .Select(p => new GamePlatform
                {
                    RawgId = p.Platform.Id,
                    Name = p.Platform.Name,
                    Abbreviation = p.Platform.Slug,
                    Family = MapPlatformFamily(p.Platform.Slug)
                })
                .ToList();
        }

        private static PlatformFamily MapPlatformFamily(string slug)
        {
            if (string.IsNullOrEmpty(slug))
            {
                return PlatformFamily.Unknown;
            }

            slug = slug.ToLower();

            if (slug.Contains("pc") || slug.Contains("windows"))
            {
                return PlatformFamily.PC;
            }

            if (slug.Contains("linux"))
            {
                return PlatformFamily.Linux;
            }

            if (slug.Contains("mac") || slug.Contains("macos"))
            {
                return PlatformFamily.Mac;
            }

            if (slug == "playstation5")
            {
                return PlatformFamily.SonyPS5;
            }

            if (slug == "playstation4")
            {
                return PlatformFamily.SonyPS4;
            }

            if (slug.Contains("playstation") || slug.Contains("ps"))
            {
                return PlatformFamily.PlayStation;
            }

            if (slug.Contains("xbox"))
            {
                return PlatformFamily.Xbox;
            }

            // Must precede the plain "switch" test: RAWG's slug is
            // "nintendo-switch-2" and would otherwise land on Switch 1.
            if (slug.Contains("switch-2") || slug.Contains("switch2"))
            {
                return PlatformFamily.NintendoSwitch2;
            }

            if (slug.Contains("switch"))
            {
                return PlatformFamily.NintendoSwitch;
            }

            if (slug.Contains("wii-u") || slug.Contains("wiiu"))
            {
                return PlatformFamily.NintendoWiiU;
            }

            if (slug.Contains("wii"))
            {
                return PlatformFamily.NintendoWii;
            }

            if (slug.Contains("3ds"))
            {
                return PlatformFamily.Nintendo3DS;
            }

            if (slug.Contains("nintendo-ds") || slug.Contains("nds"))
            {
                return PlatformFamily.NintendoDS;
            }

            if (slug.Contains("game-boy-advance") || slug.Contains("gba"))
            {
                return PlatformFamily.NintendoGBA;
            }

            if (slug.Contains("game-boy-color") || slug.Contains("gbc"))
            {
                return PlatformFamily.NintendoGBC;
            }

            if (slug.Contains("game-boy") || slug.Contains("gb"))
            {
                return PlatformFamily.NintendoGB;
            }

            if (slug.Contains("nintendo"))
            {
                return PlatformFamily.Nintendo;
            }

            if (slug.Contains("ios") || slug.Contains("android"))
            {
                return PlatformFamily.Mobile;
            }

            return PlatformFamily.Unknown;
        }

        private static GameStatusType GetStatus(bool tba, DateTime? released)
        {
            if (tba)
            {
                return GameStatusType.TBA;
            }

            return released > DateTime.UtcNow ? GameStatusType.Announced : GameStatusType.Released;
        }

        private static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return string.Empty;
            }

            return Regex.Replace(html, "<.*?>", string.Empty);
        }
    }
}
