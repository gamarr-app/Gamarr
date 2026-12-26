using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.Steam.Resource;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.Steam
{
    /// <summary>
    /// Turns Steam store responses into library metadata.
    /// </summary>
    public static class SteamGameMapper
    {
        public static GameMetadata MapSearchItem(SteamSearchItem item)
        {
            var metadata = new GameMetadata
            {
                SteamAppId = item.Id,
                Title = item.Name,
                CleanTitle = item.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(item.Name, item.Id),
                Platforms = MapPlatforms(item.Platforms),
                Status = GameStatusType.Released,
                LastInfoSync = DateTime.UtcNow,
                GameType = GameType.MainGame,
                Genres = new List<string>(),
                Ratings = new Ratings(),
                Images = new List<MediaCover.MediaCover>()
            };

            if (!string.IsNullOrEmpty(item.Metascore) && int.TryParse(item.Metascore, out var metascore) && metascore > 0)
            {
                metadata.Ratings.Metacritic = new RatingChild
                {
                    Value = metascore,
                    Type = RatingType.Critic
                };
            }

            AddCdnPosters(metadata, item.Id);

            if (!string.IsNullOrEmpty(item.TinyImage))
            {
                metadata.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, item.TinyImage));
            }

            return metadata;
        }

        public static GameMetadata Map(SteamGameData data)
        {
            var game = new GameMetadata
            {
                SteamAppId = data.Steam_Appid,
                Title = data.Name,
                CleanTitle = data.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(data.Name, data.Steam_Appid),
                Overview = StripHtml(data.About_The_Game ?? data.Detailed_Description ?? data.Short_Description),
                Website = data.Website,
                Status = GetStatus(data.Release_Date),
                Year = ParseYear(data.Release_Date?.Date),
                Genres = data.Genres?.Select(g => g.Description).ToList() ?? new List<string>(),
                Platforms = MapPlatforms(data.Platforms),
                Developer = data.Developers?.FirstOrDefault(),

                // Studio drives the "Developer" column/sort in the UI (same
                // convention as the IGDB mapper)
                Studio = data.Developers?.FirstOrDefault(),
                Publisher = data.Publishers?.FirstOrDefault(),
                Certification = MapAgeRating(data.Required_Age),
                LastInfoSync = DateTime.UtcNow,
                GameType = MapGameType(data.Type)
            };

            // Parse release date
            if (data.Release_Date != null && !string.IsNullOrEmpty(data.Release_Date.Date))
            {
                var releaseDate = ParseReleaseDate(data.Release_Date.Date);
                if (releaseDate.HasValue)
                {
                    game.PhysicalRelease = releaseDate.Value;
                    game.DigitalRelease = releaseDate.Value;
                }
            }

            // Set DLC IDs if this is a base game
            if (data.Dlc != null && data.Dlc.Any())
            {
                game.SteamDlcIds = data.Dlc.ToList();
            }

            // Set ratings - only Metacritic since Steam doesn't have IGDB ratings
            game.Ratings = new Ratings();

            if (data.Metacritic != null && data.Metacritic.Score > 0)
            {
                game.Ratings.Metacritic = new RatingChild
                {
                    Value = data.Metacritic.Score,
                    Type = RatingType.Critic
                };
            }

            // Set images
            game.Images = new List<MediaCover.MediaCover>();

            AddCdnPosters(game, data.Steam_Appid);

            // For DLCs, use parent game's poster as fallback (DLCs often lack vertical posters)
            if (data.Fullgame != null && int.TryParse(data.Fullgame.Appid, out var parentAppId))
            {
                game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, Poster(parentAppId)));
            }

            // Add header image from API response as last resort fallback (horizontal 460x215)
            if (!string.IsNullOrEmpty(data.Header_Image))
            {
                game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, data.Header_Image));
            }

            // Use background as fanart
            if (!string.IsNullOrEmpty(data.Background_Raw ?? data.Background))
            {
                game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Fanart, data.Background_Raw ?? data.Background));
            }

            if (data.Screenshots != null)
            {
                foreach (var screenshot in data.Screenshots.Take(5))
                {
                    game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Screenshot, screenshot.Path_Full));
                }
            }

            return game;
        }

        // The vertical poster. New CDN for recent games, old CDN for older games
        private static void AddCdnPosters(GameMetadata game, int appId)
        {
            game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, Poster(appId)));
            game.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, $"https://steamcdn-a.akamaihd.net/steam/apps/{appId}/library_600x900.jpg"));
        }

        private static string Poster(int appId)
        {
            return $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg";
        }

        private static List<GamePlatform> MapPlatforms(SteamPlatforms platforms)
        {
            var result = new List<GamePlatform>();

            if (platforms == null)
            {
                return result;
            }

            if (platforms.Windows)
            {
                result.Add(new GamePlatform
                {
                    Name = "PC (Windows)",
                    Abbreviation = "win",
                    Family = PlatformFamily.PC
                });
            }

            if (platforms.Mac)
            {
                result.Add(new GamePlatform
                {
                    Name = "Mac",
                    Abbreviation = "mac",
                    Family = PlatformFamily.Mac
                });
            }

            if (platforms.Linux)
            {
                result.Add(new GamePlatform
                {
                    Name = "Linux",
                    Abbreviation = "linux",
                    Family = PlatformFamily.Linux
                });
            }

            return result;
        }

        private static GameStatusType GetStatus(SteamReleaseDate releaseDate)
        {
            if (releaseDate == null)
            {
                return GameStatusType.Released;
            }

            if (releaseDate.Coming_Soon)
            {
                return GameStatusType.Announced;
            }

            return GameStatusType.Released;
        }

        private static int ParseYear(string dateString)
        {
            if (string.IsNullOrEmpty(dateString))
            {
                return 0;
            }

            var date = ParseReleaseDate(dateString);
            return date?.Year ?? 0;
        }

        private static DateTime? ParseReleaseDate(string dateString)
        {
            if (string.IsNullOrEmpty(dateString))
            {
                return null;
            }

            string[] formats =
            {
                "MMM d, yyyy",
                "MMMM d, yyyy",
                "MMM dd, yyyy",
                "MMMM dd, yyyy",
                "d MMM, yyyy",
                "dd MMM, yyyy",
                "yyyy"
            };

            foreach (var format in formats)
            {
                if (DateTime.TryParseExact(
                    dateString,
                    format,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var result))
                {
                    return result;
                }
            }

            if (DateTime.TryParse(
                dateString,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var generalResult))
            {
                return generalResult;
            }

            var yearMatch = Regex.Match(dateString, @"\b(19|20)\d{2}\b");
            if (yearMatch.Success && int.TryParse(yearMatch.Value, out var year))
            {
                return new DateTime(year, 1, 1);
            }

            return null;
        }

        private static string MapAgeRating(int requiredAge)
        {
            return requiredAge switch
            {
                0 => null,
                3 => "ESRB-E",
                7 => "ESRB-E",
                10 => "ESRB-E10+",
                13 => "ESRB-T",
                16 => "ESRB-T",
                17 => "ESRB-M",
                18 => "ESRB-AO",
                _ => requiredAge >= 18 ? "ESRB-M" : null
            };
        }

        private static GameType MapGameType(string steamType)
        {
            if (string.IsNullOrEmpty(steamType))
            {
                return GameType.MainGame;
            }

            return steamType.ToLowerInvariant() switch
            {
                "game" => GameType.MainGame,
                "dlc" => GameType.DlcAddon,

                // GameType has no Demo member: demo-ness is modelled as ReleaseContentType.Demo on
                // releases (DemoBuildSpecification), not on metadata. A Steam demo is its own appid
                // and is only reachable here by an explicit lookup, so it is recorded as a
                // MainGame entry; adding a metadata-level Demo type would need a schema and UI
                // change that is out of scope for this mapping.
                "demo" => GameType.MainGame,
                "advertising" => GameType.MainGame,
                "mod" => GameType.Mod,
                "video" => GameType.MainGame, // Should be filtered out earlier
                "music" => GameType.MainGame, // Should be filtered out earlier
                _ => GameType.MainGame
            };
        }

        private static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return string.Empty;
            }

            var result = Regex.Replace(html, "<.*?>", string.Empty);
            result = WebUtility.HtmlDecode(result);
            result = Regex.Replace(result, @"\s+", " ").Trim();

            return result;
        }
    }
}
