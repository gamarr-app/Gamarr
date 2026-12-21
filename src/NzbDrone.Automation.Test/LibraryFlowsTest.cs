using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Flows over a seeded library: Elden Ring on PC and PlayStation (one title,
    /// two platforms), Portal, Portal 2 and Half-Life 2. The tests run in order
    /// because the later ones change the library.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class LibraryFlowsTest : AutomationTest
    {
        private const int EldenRing = 119171;
        private const int Portal = 38;
        private const int Portal2 = 620;
        private const int HalfLife2 = 21;

        private string _pcFolder;
        private string _psFolder;
        private string _xboxFolder;
        private int _profileId;

        [OneTimeSetUp]
        public async Task SeedLibrary()
        {
            _pcFolder = Seed.NewTempFolder("pc");
            _psFolder = Seed.NewTempFolder("ps");
            _xboxFolder = Seed.NewTempFolder("xbox");

            foreach (var folder in new[] { _pcFolder, _psFolder, _xboxFolder })
            {
                await Seed.AddRootFolderAsync(Api, folder);
            }

            // One root folder per platform: a game's path is root + folder name,
            // so the same title on two platforms needs two roots.
            await Seed.AddPlatformRootFolderAsync(Api, "pc", _pcFolder);
            await Seed.AddPlatformRootFolderAsync(Api, "playStation", _psFolder);
            await Seed.AddPlatformRootFolderAsync(Api, "xbox", _xboxFolder);

            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            _profileId = await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId, "pc");

            await Seed.AddGameAsync(Api, "Elden Ring", EldenRing, "pc", _pcFolder, _profileId);
            await Seed.AddGameAsync(Api, "Elden Ring", EldenRing, "playStation", _psFolder, _profileId);
            await Seed.AddGameAsync(Api, "Portal", Portal, "pc", _pcFolder, _profileId);
            await Seed.AddGameAsync(Api, "Portal 2", Portal2, "pc", _pcFolder, _profileId);
            await Seed.AddGameAsync(Api, "Half-Life 2", HalfLife2, "pc", _pcFolder, _profileId);

            var games = await Seed.GamesAsync(Api);
            Assert.That(games, Has.Count.EqualTo(5), "Seeding should leave five library entries");
        }

        private async Task<JsonNode> FindGameAsync(int igdbId, string platform = null)
        {
            var games = await Seed.GamesAsync(Api);
            return games.FirstOrDefault(g => g["igdbId"].GetValue<int>() == igdbId &&
                                             (platform == null || g["platform"].GetValue<string>() == platform));
        }

        private async Task ClickToolbarAsync(string label)
        {
            await Page.GetByTitle(label, new () { Exact = true }).First.ClickAsync();
        }

        private async Task OpenViewAsync(string view)
        {
            await NavigateToAsync("/");
            await Expect(Page.Locator("div[class*='GameIndex']").First).ToBeVisibleAsync();

            await Page.GetByRole(AriaRole.Button, new () { Name = "View ▾", Exact = true }).ClickAsync();
            await Page.GetByRole(AriaRole.Menuitemradio, new () { Name = view, Exact = true }).ClickAsync();
        }

        [Test]
        [Order(1)]
        public async Task Index_Posters_Group_One_Title_Across_Platforms()
        {
            await NavigateToAsync("/");

            await Expect(Page.Locator("div[title='Portal']")).ToHaveCountAsync(1);
            await Expect(Page.Locator("div[title='Portal 2']")).ToHaveCountAsync(1);
            await Expect(Page.Locator("div[title='Half-Life 2']")).ToHaveCountAsync(1);

            // Two library entries, one card, one status chip per platform. The chip
            // shows the short name; its tooltip names the platform in full.
            var eldenRing = Page.Locator("div[title='Elden Ring']");
            await Expect(eldenRing).ToHaveCountAsync(1);
            await Expect(eldenRing.Locator("a[title^='PC (Windows):']")).ToHaveCountAsync(1);
            await Expect(eldenRing.Locator("a[title^='PlayStation:']")).ToHaveCountAsync(1);

            await TakeScreenshotAsync("index_posters");
        }

        [Test]
        [Order(2)]
        public async Task Index_Table_Lists_Every_Library_Entry()
        {
            await OpenViewAsync("Table");

            // The table does not group: one row per library entry.
            await Expect(Page.GetByRole(AriaRole.Link, new () { Name = "Elden Ring", Exact = true })).ToHaveCountAsync(2);
            await Expect(Page.GetByRole(AriaRole.Link, new () { Name = "Portal", Exact = true })).ToHaveCountAsync(1);
            await Expect(Page.GetByRole(AriaRole.Link, new () { Name = "Portal 2", Exact = true })).ToHaveCountAsync(1);
            await Expect(Page.GetByRole(AriaRole.Link, new () { Name = "Half-Life 2", Exact = true })).ToHaveCountAsync(1);

            // The platform tells the two Elden Ring entries apart.
            await Expect(Page.GetByText("PlayStation", new () { Exact = true })).ToHaveCountAsync(1);

            await TakeScreenshotAsync("index_table");
        }

        [Test]
        [Order(3)]
        public async Task Index_Overview_Shows_The_Library()
        {
            await OpenViewAsync("Overview");

            // Posters show the same titles, so check that the view itself changed.
            await Expect(Page.Locator("div[class*='GameIndexOverview-content']").First).ToBeVisibleAsync();
            await Expect(Page.GetByText("Portal 2", new () { Exact = true }).First).ToBeVisibleAsync();
            await Expect(Page.GetByText("Half-Life 2", new () { Exact = true }).First).ToBeVisibleAsync();

            await TakeScreenshotAsync("index_overview");
        }

        [Test]
        [Order(4)]
        public async Task Details_Page_Shows_The_Game()
        {
            var game = await FindGameAsync(Portal2);

            await NavigateToAsync($"/game/{game["titleSlug"].GetValue<string>()}");

            await Expect(Page.Locator("div[class*='GameDetails-title']").First).ToContainTextAsync("Portal 2");
            await Expect(Page.GetByText(Seed.ProfileName, new () { Exact = true }).First).ToBeVisibleAsync();
            await Expect(Page.GetByText(game["path"].GetValue<string>(), new () { Exact = true }).First).ToBeVisibleAsync();

            await TakeScreenshotAsync("game_details");
        }

        [Test]
        [Order(5)]
        public async Task Add_New_Offers_Only_Uncovered_Platforms_Of_An_Owned_Title()
        {
            await NavigateToAsync("/add/new");

            await Page.Locator("input[class*='searchInput']").FillAsync("Elden Ring");

            // Owned on PC and PlayStation, shipped on Xbox as well: flagged as in
            // the library, but still addable for the platform that is missing.
            var result = Page.Locator("div[class*='AddNewGameSearchResult-searchResult']").Filter(new () { HasText = "Elden Ring" });
            await Expect(result).ToHaveCountAsync(1);
            await Expect(result.Locator("[title='Already in your library']")).ToHaveCountAsync(1);

            await TakeScreenshotAsync("add_new_partly_owned");

            await result.Locator("[class*='underlay']").First.ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            var platform = Dropdown(modal, "Platform");

            await Expect(platform).ToBeVisibleAsync();
            await Expect(platform).ToContainTextAsync("Xbox");

            await platform.ClickAsync();
            await Expect(DropdownOption("Nintendo Switch")).ToHaveCountAsync(1);
            await Expect(DropdownOption("PC (Windows)")).ToHaveCountAsync(0);
            await Expect(DropdownOption("PlayStation")).ToHaveCountAsync(0);
            await DropdownOption("Xbox").ClickAsync();

            await SelectAsync(modal, "Quality Profile", Seed.ProfileName);

            await TakeScreenshotAsync("add_new_platform_dialog");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Add Game", Exact = true }).ClickAsync();

            // A successful add closes the dialog; all three platforms are covered now.
            await Expect(modal).ToHaveCountAsync(0);

            var xbox = await Seed.GamesAsync(Api);
            var eldenRings = xbox.Where(g => g["igdbId"].GetValue<int>() == EldenRing).ToList();
            Assert.That(eldenRings.Select(g => g["platform"].GetValue<string>()), Is.EquivalentTo(new[] { "pc", "playStation", "xbox" }));

            await TakeScreenshotAsync("add_new_fully_owned");
        }

        [Test]
        [Order(6)]
        public async Task Add_Platform_Button_Adds_Another_Platform_From_The_Game_Page()
        {
            var game = await FindGameAsync(Portal2);

            await NavigateToAsync($"/game/{game["titleSlug"].GetValue<string>()}");

            // Owned on PC only, while the title also ships on other platforms.
            await Page.GetByTitle("Add Platform", new () { Exact = true }).First.ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            var platform = Dropdown(modal, "Platform");

            await Expect(modal).ToContainTextAsync("Portal 2");
            await Expect(platform).ToBeVisibleAsync();

            // The platform the library already covers is not offered, and the
            // dialog opens on one that is.
            await Expect(platform).ToContainTextAsync("Xbox");

            await platform.ClickAsync();
            await Expect(DropdownOption("Nintendo Switch")).ToHaveCountAsync(1);
            await Expect(DropdownOption("PC (Windows)")).ToHaveCountAsync(0);
            await Expect(DropdownOption("Any")).ToHaveCountAsync(0);
            await DropdownOption("Xbox").ClickAsync();

            await SelectAsync(modal, "Quality Profile", Seed.ProfileName);

            await TakeScreenshotAsync("add_platform_dialog");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Add Game", Exact = true }).ClickAsync();
            await Expect(modal).ToHaveCountAsync(0);

            var portal2 = (await Seed.GamesAsync(Api)).Where(g => g["igdbId"].GetValue<int>() == Portal2).ToList();
            Assert.That(portal2.Select(g => g["platform"].GetValue<string>()), Is.EquivalentTo(new[] { "pc", "xbox" }));
            Assert.That(portal2.Select(g => g["path"].GetValue<string>()).Distinct().Count(), Is.EqualTo(2), "Each platform gets its own folder");

            await TakeScreenshotAsync("add_platform_done");
        }

        [Test]
        [Order(7)]
        public async Task Edit_Game_Saves_Monitored_Flag()
        {
            var game = await FindGameAsync(Portal);
            Assert.That(game["monitored"].GetValue<bool>(), Is.True);

            await NavigateToAsync($"/game/{game["titleSlug"].GetValue<string>()}");
            await ClickToolbarAsync("Edit");

            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync("Edit - Portal");

            await modal.Locator("label:has(input[name='monitored'])").ClickAsync();
            await Expect(modal.Locator("input[name='monitored']")).Not.ToBeCheckedAsync();

            await TakeScreenshotAsync("edit_game");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Save", Exact = true }).ClickAsync();
            await Expect(modal).ToHaveCountAsync(0);

            var saved = await FindGameAsync(Portal);
            Assert.That(saved["monitored"].GetValue<bool>(), Is.False);
        }

        [Test]
        [Order(8)]
        public async Task Delete_Game_Removes_It_From_The_Library()
        {
            var game = await FindGameAsync(HalfLife2);

            await NavigateToAsync($"/game/{game["titleSlug"].GetValue<string>()}");
            await ClickToolbarAsync("Delete");

            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync("Delete - Half-Life 2");

            await TakeScreenshotAsync("delete_game");

            // The dialog closes as soon as Delete is pressed, before the server has
            // answered, so wait for the answer and not for the dialog.
            var response = await Page.RunAndWaitForResponseAsync(
                () => modal.GetByRole(AriaRole.Button, new () { Name = "Delete", Exact = true }).ClickAsync(),
                r => r.Request.Method == "DELETE" && r.Url.Contains("/api/v3/game/"));
            Assert.That(response.Ok, Is.True, $"Delete answered {response.Status}");

            await Expect(modal).ToHaveCountAsync(0);
            Assert.That(await FindGameAsync(HalfLife2), Is.Null);

            await NavigateToAsync("/");
            await Expect(Page.Locator("div[title='Half-Life 2']")).ToHaveCountAsync(0);
            await Expect(Page.Locator("div[title='Portal 2']")).ToHaveCountAsync(1);
        }

        // #311: a game added into the Switch 2 folder was stored as PC, and the next
        // dialog did not open on the platform added last.
        [Test]
        [Order(9)]
        public async Task Add_New_Follows_The_Picked_Folder_And_Remembers_The_Platform()
        {
            await NavigateToAsync("/add/new");
            await Page.Locator("input[class*='searchInput']").FillAsync("Half-Life 2");

            // Not in the library (deleted above), so every platform is on offer.
            await SearchResult("Half-Life 2").Locator("[class*='underlay']").First.ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            var platform = Dropdown(modal, "Platform");

            await SelectAsync(modal, "Platform", "PC (Windows)");
            await Expect(Dropdown(modal, "Root Folder")).ToContainTextAsync(_pcFolder);

            await SelectRootFolderAsync(modal, _psFolder);
            await Expect(platform).ToContainTextAsync("PlayStation");

            await SelectAsync(modal, "Quality Profile", Seed.ProfileName);
            await TakeScreenshotAsync("add_new_folder_sets_platform");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Add Game", Exact = true }).ClickAsync();
            await Expect(modal).ToHaveCountAsync(0);

            var added = await FindGameAsync(HalfLife2);
            Assert.That(added["platform"].GetValue<string>(), Is.EqualTo("playStation"));
            Assert.That(added["path"].GetValue<string>(), Does.StartWith(_psFolder));

            await SearchResult("Half-Life 2: Episode One").Locator("[class*='underlay']").First.ClickAsync();
            await Expect(modal).ToContainTextAsync("Episode One");
            await Expect(platform).ToContainTextAsync("PlayStation");
            await Expect(Dropdown(modal, "Root Folder")).ToContainTextAsync(_psFolder);

            await TakeScreenshotAsync("add_new_remembers_platform");
        }

        private ILocator SearchResult(string title)
        {
            // The title is followed by the year, and one title can start another.
            var exactTitle = new Regex($@"^\s*{title}\s*(\(\d{{4}}\))?\s*$");

            return Page.Locator("div[class*='AddNewGameSearchResult-searchResult']")
                       .Filter(new () { Has = Page.Locator("div[class*='AddNewGameSearchResult-title']").Filter(new () { HasTextRegex = exactTitle }) });
        }

        private async Task SelectRootFolderAsync(ILocator form, string path)
        {
            // Options show the game's folder after the path, so match on part of it.
            await Dropdown(form, "Root Folder").ClickAsync();
            await Page.Locator("div[class*='EnhancedSelectInput-optionsContainer']").GetByText(path).First.ClickAsync();
            await Expect(Dropdown(form, "Root Folder")).ToContainTextAsync(path);
        }
    }
}
