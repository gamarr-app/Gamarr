using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Games;

namespace NzbDrone.Core.MetadataSource
{
    /// <summary>
    /// Matches the search results of the metadata sources by title and merges
    /// the ones that are the same game.
    /// </summary>
    public static class SearchHitMerger
    {
        /// <summary>
        /// Adds one source's hits to the results keyed by normalized title; a
        /// title already there takes what it is missing from the new hit.
        /// </summary>
        public static void Add(Dictionary<string, Game> results, List<Game> hits)
        {
            foreach (var game in hits)
            {
                var normalizedTitle = NormalizeTitle(game.Title);

                if (results.TryGetValue(normalizedTitle, out var existing))
                {
                    Merge(existing, game);
                }
                else
                {
                    results[normalizedTitle] = game;
                }
            }
        }

        /// <summary>
        /// Collapses rows that share a normalized title down to one, keeping the
        /// most complete row rather than whichever the source happened to return
        /// first.
        ///
        /// IGDB carries several rows for a popular title: the released original
        /// plus unreleased fan ports and stubs. Searching "Metroid Dread"
        /// returns id 323061 (PC, no release date, a stub) BEFORE id 15698 (the
        /// real Nintendo Switch game). The merged results are keyed on the
        /// normalized title, so the stub won the key and the Switch row was
        /// merged into it — and a merge never overwrites a populated field, so
        /// the surviving row kept the stub's IgdbId and its PC-only platform
        /// list. Adding that row then legitimately derived platform 'pc' for
        /// what the user searched for as a Switch exclusive.
        /// </summary>
        public static List<Game> CollapseSameTitleHits(List<Game> hits, Logger logger)
        {
            if (hits == null || hits.Count < 2)
            {
                return hits ?? new List<Game>();
            }

            var collapsed = new List<Game>();

            foreach (var group in hits.GroupBy(g => NormalizeTitle(g.Title)))
            {
                // OrderByDescending is stable, so an all-equal group keeps the
                // source's own ordering.
                var ordered = group.OrderByDescending(CompletenessScore).ToList();
                var best = ordered[0];

                foreach (var other in ordered.Skip(1))
                {
                    Merge(best, other);
                }

                if (ordered.Count > 1)
                {
                    logger.Debug("Collapsed {0} same-title rows for '{1}' onto IgdbId {2}",
                        ordered.Count,
                        CleanseLogMessage.SanitizeLogParam(best.Title),
                        best.GameMetadata?.Value?.IgdbId ?? 0);
                }

                collapsed.Add(best);
            }

            return collapsed;
        }

        /// <summary>
        /// Normalizes a title for comparison by removing punctuation, extra whitespace,
        /// and converting to lowercase. This helps identify duplicate games across providers
        /// that may format titles differently (e.g., "ELDEN RING NIGHTREIGN" vs "Elden Ring: Nightreign").
        /// </summary>
        public static string NormalizeTitle(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return string.Empty;
            }

            // Remove punctuation and special characters, keep only letters, numbers, and spaces
            var normalized = Regex.Replace(title, @"[^\p{L}\p{N}\s]", " ");

            // Normalize whitespace (multiple spaces to single space)
            normalized = Regex.Replace(normalized, @"\s+", " ");

            // Trim and lowercase
            return normalized.Trim().ToLowerInvariant();
        }

        private static void Merge(Game existing, Game secondary)
        {
            var existingMeta = existing.GameMetadata?.Value;
            var secondaryMeta = secondary.GameMetadata?.Value;

            if (existingMeta == null || secondaryMeta == null)
            {
                return;
            }

            GameMetadataMerger.MergeSearchFields(existingMeta, secondaryMeta);
        }

        /// <summary>
        /// How much a search hit actually tells us, used only to pick between
        /// rows that share a title. A released row beats an unreleased stub;
        /// a library entry always wins so an existing entry never disappears
        /// from search results.
        /// </summary>
        private static int CompletenessScore(Game game)
        {
            var meta = game?.GameMetadata?.Value;

            if (meta == null)
            {
                return -1;
            }

            var score = 0;

            if (game.Id > 0)
            {
                score += 100;
            }

            if (meta.PhysicalRelease.HasValue || meta.DigitalRelease.HasValue || meta.Year > 0)
            {
                score += 8;
            }

            if (meta.Platforms != null)
            {
                score += Math.Min(meta.Platforms.Count, 4);
            }

            if (!string.IsNullOrWhiteSpace(meta.Overview))
            {
                score += 2;
            }

            if (meta.Images != null && meta.Images.Any())
            {
                score += 1;
            }

            return score;
        }
    }
}
