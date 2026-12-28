using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Core.Games.Components;

namespace NzbDrone.Core.IndexerSearch
{
    // The titles a game search asks indexers for, where a release is not named
    // the way the library names the game.
    public static class SearchTitles
    {
        // Matches common update/patch suffixes appended by metadata sources (e.g. RAWG)
        // Examples: "- Thank You Update", "- Patch 1.5.0", "- v1.2.3", "- Update 2", "- Hotfix"
        private static readonly Regex UpdateSuffixRegex = new Regex(
            @"\s+-\s+(?:(?:v\d|patch|update|hotfix|build)\b.*|(?:\w+\s+)*update)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string WithoutUpdateSuffix(string title)
        {
            return UpdateSuffixRegex.Replace(title, string.Empty);
        }

        // Indexer queries for a DLC need the DLC name: releases are named
        // "<Game> <DLC name> DLC-GRP", so "<game title> <dlc name>" finds
        // them where the bare game title drowns them in base-game results.
        public static List<string> ForDlc(List<string> gameTitles, GameComponent component)
        {
            var dlcTitle = GetComponentSearchTitle(component);

            return gameTitles
                .Select(t => $"{t} {dlcTitle}")
                .Concat(new[] { dlcTitle })
                .Distinct(StringComparer.InvariantCultureIgnoreCase)
                .ToList();
        }

        // Imported DLC slots are titled by their release folder
        // ("Hades.The.Blood.Price.DLC-FAKE"); parse that back into words for a
        // usable query. Metadata (igdb:) slots already have a clean name.
        private static string GetComponentSearchTitle(GameComponent component)
        {
            if (!component.Key.StartsWith("import:"))
            {
                return component.Title;
            }

            var parsed = Parser.Parser.ParseGameTitle(component.Title);

            return parsed?.GameTitle ?? component.Title.Replace('.', ' ');
        }
    }
}
