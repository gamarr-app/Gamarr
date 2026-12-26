using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.AlternativeTitles;
using NzbDrone.Core.Games.Collections;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.IGDB.Resource;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.IGDB
{
    /// <summary>
    /// Turns IGDB responses into library metadata.
    /// </summary>
    public static class IgdbGameMapper
    {
        public static GameMetadata MapGame(IgdbGameResource resource)
        {
            var game = new GameMetadata
            {
                IgdbId = resource.Id,
                IgdbSlug = resource.Slug,
                Title = resource.Name,
                OriginalTitle = resource.Name,
                CleanTitle = resource.Name.CleanGameTitle(),
                SortTitle = GameTitleNormalizer.Normalize(resource.Name, resource.Id),
                CleanOriginalTitle = resource.Name.CleanGameTitle(),
                Overview = resource.Summary ?? resource.Storyline,
                GameType = (GameType)resource.Category,
                Website = resource.Url,

                // An entry can link demos and re-releases too; the original app has the lowest number
                LinkedSteamAppId = resource.ExternalGames?.Select(e => e.GetSteamAppId()).Where(id => id > 0).Min() ?? 0
            };

            // Release date
            if (resource.FirstReleaseDate.HasValue)
            {
                var releaseDate = DateTimeOffset.FromUnixTimeSeconds(resource.FirstReleaseDate.Value).DateTime;
                game.DigitalRelease = releaseDate;
                game.Year = releaseDate.Year;
            }

            // Ratings - IGDB returns 0-100 scale, keep it as-is for display
            game.Ratings = new Ratings();
            if (resource.TotalRating.HasValue)
            {
                game.Ratings.Igdb = new RatingChild
                {
                    Value = (decimal)resource.TotalRating.Value,
                    Votes = resource.TotalRatingCount ?? 0
                };
            }

            game.AggregatedRating = resource.AggregatedRating;
            game.AggregatedRatingCount = resource.AggregatedRatingCount;
            game.Popularity = resource.Follows ?? resource.Hypes ?? 0;

            // Images
            game.Images = new List<MediaCover.MediaCover>();
            if (resource.Cover != null)
            {
                game.Images.Add(new MediaCover.MediaCover
                {
                    CoverType = MediaCoverTypes.Poster,
                    RemoteUrl = resource.Cover.GetImageUrl("cover_big")
                });
            }

            if (resource.Artworks != null)
            {
                foreach (var artwork in resource.Artworks.Take(3))
                {
                    game.Images.Add(new MediaCover.MediaCover
                    {
                        CoverType = MediaCoverTypes.Fanart,
                        RemoteUrl = artwork.GetImageUrl("1080p")
                    });
                }
            }

            if (resource.Screenshots != null)
            {
                foreach (var screenshot in resource.Screenshots.Take(5))
                {
                    game.Images.Add(new MediaCover.MediaCover
                    {
                        CoverType = MediaCoverTypes.Screenshot,
                        RemoteUrl = screenshot.GetImageUrl("screenshot_big")
                    });
                }
            }

            // Genres
            game.Genres = resource.Genres?.Select(g => g.Name).ToList() ?? new List<string>();

            // Themes
            game.Themes = resource.Themes?.Select(t => t.Name).ToList() ?? new List<string>();

            // Game modes
            game.GameModes = resource.GameModes?.Select(m => m.Name).ToList() ?? new List<string>();

            // Keywords
            game.Keywords = resource.Keywords?.Select(k => k.Name).ToList() ?? new List<string>();

            // Platforms
            game.Platforms = resource.Platforms?.Select(p => new GamePlatform
            {
                IgdbId = p.Id,
                Name = p.Name,
                Abbreviation = p.Abbreviation,
                Slug = p.Slug,
                Category = p.Category.HasValue ? (GamePlatformCategory)p.Category.Value : GamePlatformCategory.Console,
                Generation = p.Generation,
                Family = GamePlatform.MapPlatformFamily(p.Id, p.PlatformFamily?.Id),
                ReleaseYear = resource.GetReleaseYear(p.Id)
            }).ToList() ?? new List<GamePlatform>();

            // Companies (Developer/Publisher)
            if (resource.InvolvedCompanies != null)
            {
                var developers = resource.InvolvedCompanies
                    .Where(ic => ic.Developer && ic.Company != null)
                    .Select(ic => ic.Company.Name)
                    .ToList();

                var publishers = resource.InvolvedCompanies
                    .Where(ic => ic.Publisher && ic.Company != null)
                    .Select(ic => ic.Company.Name)
                    .ToList();

                game.Developer = string.Join(", ", developers);
                game.Publisher = string.Join(", ", publishers);
                game.Studio = game.Developer;
            }

            // Game engine
            if (resource.GameEngines != null && resource.GameEngines.Any())
            {
                game.GameEngine = resource.GameEngines.First().Name;
            }

            // Alternative titles
            if (resource.AlternativeNames != null)
            {
                game.AlternativeTitles = resource.AlternativeNames.Select(an => new AlternativeTitle
                {
                    Title = an.Name,
                    CleanTitle = an.Name.CleanGameTitle(),
                    SourceType = SourceType.Igdb
                }).ToList();
            }

            // Collection/Franchise
            if (resource.Collection != null)
            {
                game.CollectionIgdbId = resource.Collection.Id;
                game.CollectionTitle = resource.Collection.Name;
            }
            else if (resource.Franchise != null)
            {
                game.CollectionIgdbId = resource.Franchise.Id;
                game.CollectionTitle = resource.Franchise.Name;
            }

            // Parent game (for DLCs)
            if (resource.ParentGame != null)
            {
                game.ParentGameId = resource.ParentGame.Id;
            }

            // DLCs and expansions
            var dlcs = new[] { resource.Dlcs, resource.Expansions, resource.StandaloneExpansions }
                .Where(list => list != null)
                .SelectMany(list => list)
                .ToList();

            game.IgdbDlcIds = dlcs.Select(d => d.Id).ToList();
            game.DlcReferences = dlcs.Select(d => new DlcReference(d.Id, d.Name)).ToList();

            // Similar games as recommendations
            if (resource.SimilarGames != null)
            {
                game.IgdbRecommendations = resource.SimilarGames.Select(s => s.Id).ToList();
            }

            // Videos (YouTube trailer)
            if (resource.Videos != null && resource.Videos.Any())
            {
                game.YouTubeTrailerId = resource.Videos.First().VideoId;
            }

            // Age rating / Certification
            if (resource.AgeRatings != null)
            {
                // Only use known rating organizations (1-7) and ratings
                var knownRatings = resource.AgeRatings.Where(ar => ar.Category >= 1 && ar.Category <= 7 && ar.GetRatingName() != null).ToList();
                var esrbRating = knownRatings.FirstOrDefault(ar => ar.Category == 1);
                var pegiRating = knownRatings.FirstOrDefault(ar => ar.Category == 2);

                var selectedRating = esrbRating ?? pegiRating ?? knownRatings.FirstOrDefault();
                if (selectedRating != null)
                {
                    game.Certification = $"{selectedRating.GetRatingOrganization()}-{selectedRating.GetRatingName()}";
                }
            }

            // Status
            game.Status = MapStatus(resource.Status);

            return game;
        }

        public static GameCollection MapCollection(IgdbCollectionResource resource)
        {
            return new GameCollection
            {
                IgdbId = resource.Id,
                Title = resource.Name,
                CleanTitle = resource.Name.CleanGameTitle(),
                SortTitle = Parser.Parser.NormalizeTitle(resource.Name),
                Games = resource.Games?.Select(g => MapGame(g)).ToList() ?? new List<GameMetadata>()
            };
        }

        private static GameStatusType MapStatus(int? igdbStatus)
        {
            // IGDB Status: 0=Released, 2=Alpha, 3=Beta, 4=Early Access, 5=Offline, 6=Cancelled, 7=Rumored, 8=Delisted
            return igdbStatus switch
            {
                0 => GameStatusType.Released,
                2 => GameStatusType.EarlyAccess,
                3 => GameStatusType.EarlyAccess,
                4 => GameStatusType.EarlyAccess,
                5 => GameStatusType.Released,
                6 => GameStatusType.Deleted,
                7 => GameStatusType.Announced,
                8 => GameStatusType.Released,
                _ => GameStatusType.Announced
            };
        }
    }
}
