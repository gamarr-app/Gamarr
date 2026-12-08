using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// A game found only on RAWG (no Steam page, no IGDB id because IGDB isn't
    /// configured) used to do nothing when Add was pressed (#296). The backend
    /// would have to call RAWG for real, so the lookup and the add are stubbed
    /// in the browser: what is checked is what the UI sends.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class RawgOnlyAddFlowsTest : AutomationTest
    {
        private const int RawgId = 777;
        private const int CreatedId = 4242;

        [OneTimeSetUp]
        public async Task SeedSettings()
        {
            var library = Seed.NewTempFolder("library");
            await Seed.AddRootFolderAsync(Api, library);

            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId);
        }

        [Test]
        public async Task Add_Sends_The_Rawg_Id_For_A_Result_Without_Igdb_Or_Steam_Id()
        {
            // A real lookup result keeps every field the UI reads; only the
            // identity is replaced.
            var lookup = (await Api.GetAsync("game/lookup?term=Portal%202")).AsArray();
            var template = lookup.First(r => r["igdbId"].GetValue<int>() == 620);
            var rawgOnly = JsonNode.Parse(template.ToJsonString()).AsObject();

            rawgOnly["id"] = 0;
            rawgOnly["igdbId"] = 0;
            rawgOnly["steamAppId"] = 0;
            rawgOnly["rawgId"] = RawgId;
            rawgOnly["title"] = "Rollcage";
            rawgOnly["sortTitle"] = "rollcage";
            rawgOnly["titleSlug"] = $"rawg-{RawgId}";
            rawgOnly["year"] = 1999;
            rawgOnly.Remove("path");
            rawgOnly.Remove("igdbSlug");

            var results = new JsonArray { rawgOnly };
            var posted = new TaskCompletionSource<JsonObject>();

            await Page.RouteAsync(new Regex(@"/api/v3/game/lookup"), async (IRoute route) =>
            {
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 200,
                    ContentType = "application/json",
                    Body = results.ToJsonString()
                });
            });

            await Page.RouteAsync(new Regex(@"/api/v3/game(\?.*)?$"), async (IRoute route) =>
            {
                if (route.Request.Method != "POST")
                {
                    await route.FallbackAsync();
                    return;
                }

                var body = JsonNode.Parse(route.Request.PostData).AsObject();
                posted.TrySetResult(JsonNode.Parse(body.ToJsonString()).AsObject());

                body["id"] = CreatedId;

                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 201,
                    ContentType = "application/json",
                    Body = body.ToJsonString()
                });
            });

            await NavigateToAsync("/add/new");

            await Page.Locator("input[class*='searchInput']").FillAsync("Rollcage");

            var result = Page.Locator("div[class*='AddNewGameSearchResult-searchResult']").Filter(new () { HasText = "Rollcage" });
            await Expect(result).ToHaveCountAsync(1);

            await TakeScreenshotAsync("rawg_only_result");

            await result.Locator("[class*='underlay']").First.ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");

            await SelectAsync(modal, "Quality Profile", Seed.ProfileName);
            await modal.GetByRole(AriaRole.Button, new () { Name = "Add Game", Exact = true }).ClickAsync();

            var request = await posted.Task.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.That(request["rawgId"].GetValue<int>(), Is.EqualTo(RawgId));
            Assert.That(request["igdbId"].GetValue<int>(), Is.EqualTo(0));
            Assert.That(request["steamAppId"].GetValue<int>(), Is.EqualTo(0));
            Assert.That(request["id"].GetValue<int>(), Is.EqualTo(0));
            Assert.That(request["title"].GetValue<string>(), Is.EqualTo("Rollcage"));

            // A successful add closes the dialog instead of leaving it as it was.
            await Expect(modal).ToHaveCountAsync(0);

            await TakeScreenshotAsync("rawg_only_added");
        }
    }
}
