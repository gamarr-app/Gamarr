using System.Text.Json.Nodes;
using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// The RomM connection from the settings page to the scan it asks for when
    /// a game file is deleted, against a fake RomM.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class RomMFlowsTest : AutomationTest
    {
        private const string ConnectionName = "Automation RomM";
        private const string AccessToken = "rmm_automation_token";

        private FakeRomM _romM;
        private int _gameFileId;

        [OneTimeSetUp]
        public async Task SeedGameWithFile()
        {
            _romM = new FakeRomM();

            var library = Seed.NewTempFolder("library");
            await Seed.AddRootFolderAsync(Api, library);

            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            var profileId = await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId);

            // The file exists before the game does, so the first scan after the
            // add picks it up.
            var gameFolder = Path.Combine(library, "Elden Ring (2022)");
            Directory.CreateDirectory(gameFolder);
            await File.WriteAllBytesAsync(Path.Combine(gameFolder, "elden-ring.iso"), new byte[4096]);

            var added = await Seed.AddGameAsync(Api, "Elden Ring", 119171, "playStation", library, profileId);
            var gameId = added["id"].GetValue<int>();

            await Api.PostAsync("command", new JsonObject { ["name"] = "RescanGame", ["gameId"] = gameId });

            var files = await GamarrApi.PollAsync(
                async () => (await Api.GetAsync($"gamefile?gameId={gameId}")).AsArray(),
                f => f.Count > 0,
                "the scan to register the file");

            _gameFileId = files[0]["id"].GetValue<int>();
        }

        [OneTimeTearDown]
        public void StopRomM()
        {
            _romM?.Dispose();
        }

        [Test]
        public async Task Added_Connection_Asks_RomM_To_Scan_After_A_File_Delete()
        {
            await NavigateToAsync("/settings/connect");
            await Page.Locator("button[class*='Notifications-addNotification']").ClickAsync();

            var implementation = Page.Locator("div[class*='AddNotificationItem-notification']")
                                     .Filter(new () { Has = Page.GetByText("RomM", new () { Exact = true }) });
            await implementation.Locator("button[class*='AddNotificationItem-underlay']").ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync("Add Connection - RomM");

            await modal.Locator("input[name='name']").FillAsync(ConnectionName);
            await modal.Locator("input[name='host']").FillAsync("127.0.0.1");
            await modal.Locator("input[name='port']").FillAsync(_romM.Port.ToString());
            await modal.Locator("input[name='accessToken']").FillAsync(AccessToken);
            await modal.Locator("input[name='accessToken']").ScrollIntoViewIfNeededAsync();

            await TakeScreenshotAsync("connection_form");

            var tested = await Page.RunAndWaitForResponseAsync(
                () => modal.GetByRole(AriaRole.Button, new () { Name = "Test", Exact = true }).ClickAsync(),
                r => r.Url.Contains("/api/v3/notification/test"));

            Assert.That(tested.Status, Is.EqualTo(200), await tested.TextAsync());

            await modal.GetByRole(AriaRole.Button, new () { Name = "Save", Exact = true }).ClickAsync();
            await Expect(modal).ToHaveCountAsync(0);

            var card = Page.Locator("div[class*='Notification-notification']").Filter(new () { HasText = ConnectionName });
            await Expect(card).ToHaveCountAsync(1);
            await Expect(card).ToContainTextAsync("On Game File Delete");

            await TakeScreenshotAsync("connection_saved");

            var permissionCheck = _romM.Requests.FirstOrDefault(r => r.Path == "/api/tasks");
            Assert.That(permissionCheck, Is.Not.Null, "Test should check that the token may run tasks");
            Assert.That(permissionCheck.Authorization, Is.EqualTo($"Bearer {AccessToken}"));

            await Api.DeleteAsync($"gamefile/{_gameFileId}");

            var scans = await GamarrApi.PollAsync(
                () => Task.FromResult(_romM.Requests.Where(r => r.Method == "POST" && r.Path == "/api/tasks/scan").ToList()),
                s => s.Count > 0,
                "Gamarr to ask RomM for a scan");

            Assert.That(scans[0].Authorization, Is.EqualTo($"Bearer {AccessToken}"));
            Assert.That(JsonNode.Parse(scans[0].Body)["type"].GetValue<string>(), Is.EqualTo("quick"));
        }
    }
}
