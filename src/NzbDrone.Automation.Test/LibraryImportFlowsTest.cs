using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Library Import over a root folder whose game folders nest by platform
    /// (PC/Portal, PS5/Portal 2, ...), with Elden Ring already owned on PC.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class LibraryImportFlowsTest : AutomationTest
    {
        private int _importRootId;

        [OneTimeSetUp]
        public async Task SeedImportFolders()
        {
            var seedLibrary = Seed.NewTempFolder("library");
            var importRoot = Seed.NewTempFolder("import");

            await Seed.AddRootFolderAsync(Api, seedLibrary);

            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            var profileId = await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId, "pc");

            // Owned on PC only, so the PC folder is "Existing" and the PS5 one is not.
            await Seed.AddGameAsync(Api, "Elden Ring", 119171, "pc", seedLibrary, profileId);

            // Game folders nest one level deep (platform/title), which is how the
            // same title can sit in two folders with the same name.
            var naming = await Api.GetAsync("config/naming");
            naming["gameFolderFormat"] = "Library/{Game Title}";
            await Api.PutAsync($"config/naming/{naming["id"]!.GetValue<int>()}", naming);

            foreach (var folder in new[]
            {
                "PC/Portal",
                "PC/Portal 2",
                "PC/Half-Life (1998)",
                "PC/Half-Life 2 (1999)",
                "PC/Portal Prelude",
                "PC/Zzyzx Quest",
                "PC/Elden Ring",
                "PS5/Elden Ring",
                "PS5/Portal 2"
            })
            {
                Directory.CreateDirectory(Path.Combine(importRoot, folder));
            }

            await Seed.AddPlatformRootFolderAsync(Api, "pc", Path.Combine(importRoot, "PC"));
            await Seed.AddPlatformRootFolderAsync(Api, "playStation", Path.Combine(importRoot, "PS5"));

            _importRootId = await Seed.AddRootFolderAsync(Api, importRoot);
        }

        private ILocator Row(string folder)
        {
            return Page.Locator("div[class*='VirtualTableRow/row']").Filter(new ()
            {
                Has = Page.Locator("div[class*='ImportGameRow/folder']").GetByText(folder, new () { Exact = true })
            });
        }

        private ILocator Tick(string folder)
        {
            return Row(folder).Locator("input[type='checkbox']").First;
        }

        private ILocator UncertainMatch(string folder)
        {
            return Row(folder).Locator("[title*='may not be the right game']");
        }

        [Test]
        [Order(1)]
        public async Task Rows_Are_Ticked_Only_For_Certain_Matches()
        {
            await NavigateToAsync($"/add/import/{_importRootId}");

            // One row per folder, even when two folders share a name.
            await Expect(Page.Locator("div[class*='ImportGameRow/folder']")).ToHaveCountAsync(9);

            // Five certain matches are ticked once every folder has been looked up.
            await Expect(Page.GetByRole(AriaRole.Button, new () { Name = "Import 5 Games" })).ToBeEnabledAsync();

            foreach (var folder in new[] { "PC/Portal", "PC/Portal 2", "PC/Half-Life (1998)", "PS5/Elden Ring", "PS5/Portal 2" })
            {
                await Expect(Tick(folder)).ToBeCheckedAsync();
                await Expect(UncertainMatch(folder)).ToHaveCountAsync(0);
            }

            // The year disagrees with the only title of that name: a suggestion.
            await Expect(Tick("PC/Half-Life 2 (1999)")).Not.ToBeCheckedAsync();
            await Expect(UncertainMatch("PC/Half-Life 2 (1999)")).ToHaveCountAsync(1);

            // The first search result is not the folder's name: a suggestion.
            await Expect(Tick("PC/Portal Prelude")).Not.ToBeCheckedAsync();
            await Expect(UncertainMatch("PC/Portal Prelude")).ToHaveCountAsync(1);

            await Expect(Row("PC/Zzyzx Quest")).ToContainTextAsync("No match found!");
            await Expect(Tick("PC/Zzyzx Quest")).Not.ToBeCheckedAsync();

            // Owned on PC, so only the PC folder is Existing.
            await Expect(Row("PC/Elden Ring").GetByText("Existing", new () { Exact = true })).ToBeVisibleAsync();
            await Expect(Tick("PC/Elden Ring")).Not.ToBeCheckedAsync();
            await Expect(Tick("PC/Elden Ring")).ToBeDisabledAsync();
            await Expect(Row("PS5/Elden Ring").GetByText("Existing", new () { Exact = true })).ToHaveCountAsync(0);

            await TakeScreenshotAsync("import_matches");
        }

        [Test]
        [Order(2)]
        public async Task Import_Adds_The_Same_Title_On_Two_Platforms()
        {
            await NavigateToAsync($"/add/import/{_importRootId}");
            await Expect(Page.GetByRole(AriaRole.Button, new () { Name = "Import 5 Games" })).ToBeEnabledAsync();

            // Half-Life is ticked correctly, but is not wanted in this library.
            await Row("PC/Half-Life (1998)").Locator("label").First.ClickAsync();
            await Expect(Tick("PC/Half-Life (1998)")).Not.ToBeCheckedAsync();

            var import = Page.GetByRole(AriaRole.Button, new () { Name = "Import 4 Games" });
            await Expect(import).ToBeEnabledAsync();

            await TakeScreenshotAsync("import_before");

            await import.ClickAsync();

            var games = await GamarrApi.PollAsync(
                () => Seed.GamesAsync(Api),
                g => g.Count >= 5,
                "the four imported games to appear in the library");

            var byTitle = games
                .GroupBy(g => g["title"]!.GetValue<string>())
                .ToDictionary(g => g.Key, g => g.Select(x => x["platform"]!.GetValue<string>()).OrderBy(x => x).ToList());

            Assert.That(games, Has.Count.EqualTo(5));
            Assert.That(byTitle["Elden Ring"], Is.EqualTo(new[] { "pc", "playStation" }));
            Assert.That(byTitle["Portal 2"], Is.EqualTo(new[] { "pc", "playStation" }));
            Assert.That(byTitle["Portal"], Is.EqualTo(new[] { "pc" }));

            await TakeScreenshotAsync("import_after");
        }
    }
}
