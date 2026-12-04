using System.Text.Json.Nodes;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// A PlayStation title (tracked per file) with one misnamed image on disk,
    /// so the Organize preview and the Manage Files dialog have content.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class GameFilesFlowsTest : AutomationTest
    {
        private const string FileName = "elden-ring-raw-dump.iso";

        private string _titleSlug;

        [OneTimeSetUp]
        public async Task SeedGameWithFile()
        {
            var library = Seed.NewTempFolder("library");
            await Seed.AddRootFolderAsync(Api, library);

            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            var profileId = await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId);

            // Renaming is off by default, and the preview says so instead of listing files.
            var naming = await Api.GetAsync("config/naming");
            naming["renameGames"] = true;
            await Api.PutAsync($"config/naming/{naming["id"]!.GetValue<int>()}", naming);

            // The file exists before the game does, so the first scan after the
            // add picks it up.
            var gameFolder = Path.Combine(library, "Elden Ring (2022)");
            Directory.CreateDirectory(gameFolder);
            await File.WriteAllBytesAsync(Path.Combine(gameFolder, FileName), new byte[4096]);

            var added = await Seed.AddGameAsync(Api, "Elden Ring", 119171, "playStation", library, profileId);
            var gameId = added["id"]!.GetValue<int>();
            _titleSlug = added["titleSlug"]!.GetValue<string>();

            await Api.PostAsync("command", new JsonObject { ["name"] = "RescanGame", ["gameId"] = gameId });

            await GamarrApi.PollAsync(
                async () => (await Api.GetAsync($"gamefile?gameId={gameId}")).AsArray().Count,
                count => count > 0,
                "the scan to register the file");

            var previews = await GamarrApi.PollAsync(
                async () => (await Api.GetAsync($"rename?gameId={gameId}")).AsArray().Count,
                count => count > 0,
                "a rename preview for the misnamed file");

            Assert.That(previews, Is.GreaterThan(0));
        }

        [Test]
        public async Task Organize_Preview_Lists_The_Rename()
        {
            await NavigateToAsync($"/game/{_titleSlug}");
            await Page.GetByTitle("Preview Rename", new () { Exact = true }).First.ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync("Organize & Rename");
            await Expect(modal).Not.ToContainTextAsync("No files needed renaming");
            await Expect(modal).Not.ToContainTextAsync("Renaming is disabled");

            var paths = modal.Locator("span[class*='OrganizePreviewRow/path']");
            await Expect(paths).ToHaveCountAsync(2);
            await Expect(paths.First).ToContainTextAsync(FileName);
            await Expect(paths.Nth(1)).Not.ToContainTextAsync(FileName);

            await TakeScreenshotAsync("organize_preview");
        }

        [Test]
        public async Task Manage_Files_Dialog_Lists_The_File()
        {
            await NavigateToAsync($"/game/{_titleSlug}");
            await Page.GetByTitle("Manage Files", new () { Exact = true }).First.ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync(FileName);
            await Expect(modal).Not.ToContainTextAsync("No game files found");

            await TakeScreenshotAsync("manage_files");
        }
    }
}
