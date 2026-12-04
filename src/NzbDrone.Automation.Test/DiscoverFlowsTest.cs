using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Discover over a library holding only Portal 2. Its similar games, Portal
    /// (Puzzle, Platform) and Half-Life 2 (Shooter, Adventure), are what
    /// Discover recommends.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class DiscoverFlowsTest : AutomationTest
    {
        private const string FilterLabel = "Puzzle games";

        [OneTimeSetUp]
        public async Task SeedLibrary()
        {
            var library = Seed.NewTempFolder("library");
            await Seed.AddRootFolderAsync(Api, library);

            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            var profileId = await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId);

            await Seed.AddGameAsync(Api, "Portal 2", 620, "pc", library, profileId);
        }

        private ILocator Title(string title)
        {
            return Page.GetByRole(AriaRole.Button, new () { Name = title, Exact = true });
        }

        private async Task OpenFilterMenuAsync()
        {
            await Page.GetByRole(AriaRole.Button, new () { Name = "Filter ▾", Exact = true }).ClickAsync();
        }

        [Test]
        [Order(1)]
        public async Task Custom_Filter_Is_Saved_And_Applied()
        {
            await NavigateToAsync("/add/discover");

            await Expect(Title("Portal").First).ToBeVisibleAsync();
            await Expect(Title("Half-Life 2").First).ToBeVisibleAsync();

            await TakeScreenshotAsync("discover_unfiltered");

            await OpenFilterMenuAsync();
            await Page.GetByRole(AriaRole.Menuitem, new () { Name = "Custom Filters", Exact = true }).ClickAsync();

            // With no saved filters the dialog opens straight on the builder.
            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync("Custom Filter");

            await modal.Locator("input[name='label']").FillAsync(FilterLabel);
            await modal.Locator("select[name='key']").SelectOptionAsync(new SelectOptionValue { Label = "Genres" });

            var value = modal.Locator("div[class*='FilterBuilderRow-valueInputContainer']").Locator("input");
            await value.FillAsync("Puzzle");
            await value.PressAsync("Enter");

            await TakeScreenshotAsync("discover_filter_builder");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Save", Exact = true }).ClickAsync();
            await Expect(modal).ToHaveCountAsync(0);

            var saved = (await Api.GetAsync("customfilter")).AsArray();
            Assert.That(saved.Select(f => f["label"].GetValue<string>()), Does.Contain(FilterLabel));
            Assert.That(saved.First(f => f["label"].GetValue<string>() == FilterLabel)["type"].GetValue<string>(), Is.EqualTo("discoverGame"));

            // Applied: only the Puzzle game is left.
            await Expect(Title("Half-Life 2")).ToHaveCountAsync(0);
            await Expect(Title("Portal").First).ToBeVisibleAsync();

            await TakeScreenshotAsync("discover_filtered");
        }

        [Test]
        [Order(2)]
        public async Task Saved_Filter_Is_Listed_After_A_Reload_And_Can_Be_Reapplied()
        {
            await NavigateToAsync("/add/discover");

            // Back to everything, then pick the saved filter from the menu.
            await OpenFilterMenuAsync();
            await Page.GetByRole(AriaRole.Menuitemradio, new () { Name = "All", Exact = true }).ClickAsync();
            await Expect(Title("Half-Life 2").First).ToBeVisibleAsync();

            await OpenFilterMenuAsync();
            await Page.GetByRole(AriaRole.Menuitemradio, new () { Name = FilterLabel, Exact = true }).ClickAsync();

            await Expect(Title("Half-Life 2")).ToHaveCountAsync(0);
            await Expect(Title("Portal").First).ToBeVisibleAsync();

            await TakeScreenshotAsync("discover_filter_reapplied");
        }
    }
}
