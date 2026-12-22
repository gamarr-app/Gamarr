using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// The "What's new" list on System > Updates (and in the "Gamarr Updated"
    /// dialog, which renders the same component) showed a release's whole body
    /// as one unbroken block. The real update list comes from GitHub, so the
    /// response is stubbed in the browser: what is checked is how the UI lists
    /// what it is given.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class UpdatesFlowsTest : AutomationTest
    {
        private const string Version = "99.0.0.1";

        private ILocator ListItem(string text)
        {
            return Page.GetByRole(AriaRole.Listitem).Filter(new () { HasTextRegex = new Regex($"^{Regex.Escape(text)}$") });
        }

        [Test]
        public async Task Update_Changes_Are_Listed_One_Per_Line()
        {
            var update = new JsonObject
            {
                ["version"] = Version,
                ["branch"] = "main",
                ["releaseDate"] = "2026-12-20T10:00:00Z",
                ["fileName"] = "Gamarr.99.0.0.1.linux-x64.tar.gz",
                ["url"] = "https://example.com/Gamarr.99.0.0.1.linux-x64.tar.gz",
                ["installed"] = false,
                ["installable"] = false,
                ["latest"] = true,
                ["hash"] = null,
                ["changes"] = new JsonObject
                {
                    // One entry holding a whole list, as the raw release body used to arrive.
                    ["new"] = new JsonArray("* Alpha change\n* Beta change\n\n* Gamma change"),
                    ["fixed"] = new JsonArray("Delta fix")
                }
            };

            await Page.RouteAsync(new Regex(@"/api/v3/update(\?.*)?$"), async (IRoute route) =>
            {
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    Status = 200,
                    ContentType = "application/json",
                    Body = new JsonArray(update).ToJsonString()
                });
            });

            await NavigateToAsync("/system/updates");

            await Expect(Page.GetByText(Version, new () { Exact = true })).ToBeVisibleAsync();

            foreach (var change in new[] { "Alpha change", "Beta change", "Gamma change", "Delta fix" })
            {
                await Expect(ListItem(change)).ToHaveCountAsync(1);
            }

            await TakeScreenshotAsync("updates_changes_listed");
        }
    }
}
