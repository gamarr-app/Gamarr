using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.MetadataSource
{
    /// <summary>
    /// Fills what one metadata source left empty from what another one knows.
    /// A populated field is never overwritten, so the first source wins.
    /// </summary>
    public static class GameMetadataMerger
    {
        // Everything a second source can add to a game looked up by id
        public static void Merge(GameMetadata existing, GameMetadata secondary, Logger logger)
        {
            if (existing == null || secondary == null)
            {
                return;
            }

            logger.Info("MergeMetadata: Merging {0} with secondary ParentGameId={1}", existing.Title, secondary.ParentGameId);

            MergeSearchFields(existing, secondary);

            // Add parent game ID if missing (for DLC linking)
            if ((existing.ParentGameId == null || existing.ParentGameId == 0) && secondary.ParentGameId > 0)
            {
                logger.Info("MergeMetadata: Setting ParentGameId to {0}", secondary.ParentGameId);
                existing.ParentGameId = secondary.ParentGameId;
            }

            // Add IGDB DLC IDs if missing
            if ((existing.IgdbDlcIds == null || !existing.IgdbDlcIds.Any()) && secondary.IgdbDlcIds != null && secondary.IgdbDlcIds.Any())
            {
                existing.IgdbDlcIds = secondary.IgdbDlcIds;
            }

            // Add Steam DLC IDs if missing
            if ((existing.SteamDlcIds == null || !existing.SteamDlcIds.Any()) && secondary.SteamDlcIds != null && secondary.SteamDlcIds.Any())
            {
                existing.SteamDlcIds = secondary.SteamDlcIds;
            }

            // Add DLC references if missing
            if ((existing.DlcReferences == null || !existing.DlcReferences.Any()) && secondary.DlcReferences != null && secondary.DlcReferences.Any())
            {
                existing.DlcReferences = secondary.DlcReferences;
            }

            // Add developer/studio/publisher if missing (Studio drives the
            // UI's Developer column and sort)
            if (string.IsNullOrEmpty(existing.Developer) && !string.IsNullOrEmpty(secondary.Developer))
            {
                existing.Developer = secondary.Developer;
            }

            if (string.IsNullOrEmpty(existing.Studio) && !string.IsNullOrEmpty(secondary.Studio))
            {
                existing.Studio = secondary.Studio;
            }

            if (string.IsNullOrEmpty(existing.Publisher) && !string.IsNullOrEmpty(secondary.Publisher))
            {
                existing.Publisher = secondary.Publisher;
            }

            // Add RAWG recommendations if missing (keep separate from IGDB recommendations)
            if ((existing.RawgRecommendations == null || !existing.RawgRecommendations.Any()) &&
                secondary.RawgRecommendations != null && secondary.RawgRecommendations.Any())
            {
                existing.RawgRecommendations = secondary.RawgRecommendations;
            }

            // Add IGDB recommendations if missing (keep separate from RAWG recommendations)
            if ((existing.IgdbRecommendations == null || !existing.IgdbRecommendations.Any()) &&
                secondary.IgdbRecommendations != null && secondary.IgdbRecommendations.Any())
            {
                existing.IgdbRecommendations = secondary.IgdbRecommendations;
            }
        }

        // What a search result shows, and the ids an add needs
        public static void MergeSearchFields(GameMetadata existing, GameMetadata secondary)
        {
            // Add IGDB ID if missing
            if (existing.IgdbId == 0 && secondary.IgdbId > 0)
            {
                existing.IgdbId = secondary.IgdbId;
            }

            // Add IGDB slug if missing
            if (string.IsNullOrEmpty(existing.IgdbSlug) && !string.IsNullOrEmpty(secondary.IgdbSlug))
            {
                existing.IgdbSlug = secondary.IgdbSlug;
            }

            // Merge images - add IGDB images at the front (they're more reliable than Steam CDN)
            if (secondary.Images != null && secondary.Images.Any())
            {
                existing.Images ??= new List<MediaCover.MediaCover>();

                // Insert IGDB images at the beginning so they're tried first
                var insertIndex = 0;
                foreach (var image in secondary.Images)
                {
                    // Only add if it's from IGDB (has igdb.com in URL)
                    if (image.RemoteUrl?.Contains("igdb.com") == true)
                    {
                        existing.Images.Insert(insertIndex++, image);
                    }
                    else if (!existing.Images.Any(i => i.CoverType == image.CoverType))
                    {
                        // For non-IGDB images, only add if we don't have this type
                        existing.Images.Add(image);
                    }
                }
            }

            // Add IGDB rating if missing
            if (secondary.Ratings?.Igdb != null && existing.Ratings?.Igdb == null)
            {
                existing.Ratings ??= new Ratings();
                existing.Ratings.Igdb = secondary.Ratings.Igdb;
            }

            // Add overview if missing
            if (string.IsNullOrEmpty(existing.Overview) && !string.IsNullOrEmpty(secondary.Overview))
            {
                existing.Overview = secondary.Overview;
            }

            // Add genres if missing
            if ((existing.Genres == null || !existing.Genres.Any()) && secondary.Genres != null && secondary.Genres.Any())
            {
                existing.Genres = secondary.Genres;
            }
        }
    }
}
