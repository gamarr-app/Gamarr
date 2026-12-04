using System.Text.Json.Nodes;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Seeds a throwaway instance through its API and on-disk temp folders.
    /// Games come from the mock IGDB data in NzbDrone.Core.Test/Files/MockData,
    /// looked up and added the same way the UI does it.
    /// </summary>
    public static class Seed
    {
        public const string ProfileName = "Automation Profile";
        public const string FormatName = "Automation GOG";

        public static string NewTempFolder(string name)
        {
            var path = Path.Combine(Path.GetTempPath(), "gamarr-automation", Guid.NewGuid().ToString("N"), name);
            Directory.CreateDirectory(path);
            return path;
        }

        public static async Task<int> AddRootFolderAsync(GamarrApi api, string path)
        {
            var created = await api.PostAsync("rootfolder", new JsonObject { ["path"] = path });
            return created["id"].GetValue<int>();
        }

        public static async Task AddPlatformRootFolderAsync(GamarrApi api, string platform, string path)
        {
            await api.PostAsync("platformrootfolder", new JsonObject { ["platform"] = platform, ["path"] = path });
        }

        public static async Task<int> AddCustomFormatAsync(GamarrApi api, string name, string releaseTitleRegex)
        {
            var created = await api.PostAsync("customformat", new JsonObject
            {
                ["name"] = name,
                ["includeCustomFormatWhenRenaming"] = false,
                ["specifications"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["name"] = "Release title",
                        ["implementation"] = "ReleaseTitleSpecification",
                        ["negate"] = false,
                        ["required"] = false,
                        ["fields"] = new JsonArray { new JsonObject { ["name"] = "value", ["value"] = releaseTitleRegex } }
                    }
                }
            });

            return created["id"].GetValue<int>();
        }

        /// <summary>Clones the built-in "Any" profile under a new name, scoring the custom format.</summary>
        public static async Task<int> AddQualityProfileAsync(GamarrApi api, string name, int customFormatId, params string[] preferredPlatforms)
        {
            var profiles = (await api.GetAsync("qualityprofile")).AsArray();
            var template = profiles.First(p => p["name"].GetValue<string>() == "Any").AsObject();
            var clone = JsonNode.Parse(template.ToJsonString()).AsObject();

            clone.Remove("id");
            clone["name"] = name;

            var platforms = new JsonArray();

            foreach (var platform in preferredPlatforms)
            {
                platforms.Add(platform);
            }

            clone["preferredPlatforms"] = platforms;

            var formatItems = clone["formatItems"].AsArray();
            var item = formatItems.FirstOrDefault(f => f["format"].GetValue<int>() == customFormatId);
            Assert.That(item, Is.Not.Null, "The new custom format should be listed on a cloned profile");
            item["score"] = 100;

            var created = await api.PostAsync("qualityprofile", clone);
            return created["id"].GetValue<int>();
        }

        /// <summary>
        /// Looks the term up (mock IGDB) and adds the result with the given igdb id,
        /// the way the Add New dialog posts it.
        /// </summary>
        public static async Task<JsonNode> AddGameAsync(GamarrApi api, string term, int igdbId, string platform, string rootFolderPath, int qualityProfileId)
        {
            var results = (await api.GetAsync($"game/lookup?term={Uri.EscapeDataString(term)}")).AsArray();
            var match = results.FirstOrDefault(r => r["igdbId"].GetValue<int>() == igdbId);
            Assert.That(match, Is.Not.Null, $"Mock lookup for '{term}' should return igdb id {igdbId}");

            var game = JsonNode.Parse(match.ToJsonString()).AsObject();

            // A title already in the library comes back from the lookup as that
            // library entry, path and all. The new platform gets its own path
            // from its root folder, as the Add New dialog does.
            game["id"] = 0;
            game.Remove("path");

            game["platform"] = platform;
            game["rootFolderPath"] = rootFolderPath;
            game["qualityProfileId"] = qualityProfileId;
            game["monitored"] = true;
            game["monitorUpdates"] = true;
            game["minimumAvailability"] = "released";
            game["tags"] = new JsonArray();
            game["addOptions"] = new JsonObject { ["monitor"] = "gameOnly", ["searchForGame"] = false };

            return await api.PostAsync("game", game);
        }

        /// <summary>The games in the library, as the API returns them.</summary>
        public static async Task<List<JsonNode>> GamesAsync(GamarrApi api)
        {
            return (await api.GetAsync("game")).AsArray().ToList();
        }
    }
}
