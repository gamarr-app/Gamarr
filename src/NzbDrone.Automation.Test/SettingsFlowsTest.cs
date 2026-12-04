using System.Text.Json.Nodes;
using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    [TestFixture]
    [FlowAutomationTest]
    public class SettingsFlowsTest : AutomationTest
    {
        private const string DisposableProfile = "Disposable Profile";
        private const string MappingHost = "seedbox.example";

        [OneTimeSetUp]
        public async Task SeedSettings()
        {
            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId, "pc");
            await Seed.AddQualityProfileAsync(Api, DisposableProfile, formatId);

            await Api.PostAsync("remotepathmapping", new JsonObject
            {
                ["host"] = MappingHost,
                ["remotePath"] = "/remote/downloads/",
                ["localPath"] = Seed.NewTempFolder("downloads")
            });
        }

        private async Task<JsonNode> ProfileAsync(string name)
        {
            var profiles = (await Api.GetAsync("qualityprofile")).AsArray();
            return profiles.FirstOrDefault(p => p["name"].GetValue<string>() == name);
        }

        private ILocator ProfileCard(string name)
        {
            // The whole card is one button lying under its text.
            return Page.Locator("div[class*='QualityProfile-qualityProfile']")
                       .Filter(new () { Has = Page.GetByText(name, new () { Exact = true }) })
                       .Locator("button[class*='Card-underlay']");
        }

        [Test]
        [Order(1)]
        public async Task Preferred_Platforms_Are_Saved_And_Survive_A_Reload()
        {
            await NavigateToAsync("/settings/profiles");
            await ProfileCard(Seed.ProfileName).ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync("Edit Quality Profile");

            var group = modal.Locator("div[class*='FormGroup-group']").Filter(new () { HasText = "Preferred Platforms" });
            var chips = group.Locator("div[class*='TagInputTag-tag']");
            await Expect(chips).ToHaveCountAsync(1);
            await Expect(chips.First).ToContainTextAsync("PC");

            await group.Locator("input").FillAsync("PlayStation");
            await group.Locator("input").PressAsync("Enter");

            await Expect(chips).ToHaveCountAsync(2);
            await Expect(chips.Nth(1)).ToContainTextAsync("PlayStation");

            await TakeScreenshotAsync("profile_platforms_edited");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Save", Exact = true }).ClickAsync();
            await Expect(modal).ToHaveCountAsync(0);

            var saved = await ProfileAsync(Seed.ProfileName);
            Assert.That(saved["preferredPlatforms"].AsArray().Select(p => p.GetValue<string>()), Is.EqualTo(new[] { "pc", "playStation" }));

            await Page.ReloadAsync(new () { WaitUntil = WaitUntilState.Commit });
            await WaitForNoSpinner();
            await ProfileCard(Seed.ProfileName).ClickAsync();

            await Expect(chips).ToHaveCountAsync(2);
            await Expect(chips.First).ToContainTextAsync("PC");
            await Expect(chips.Nth(1)).ToContainTextAsync("PlayStation");

            await TakeScreenshotAsync("profile_platforms_reloaded");
        }

        [Test]
        [Order(2)]
        public async Task Quality_Profile_Delete_Button_Opens_Confirmation()
        {
            await NavigateToAsync("/settings/profiles");
            await ProfileCard(DisposableProfile).ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            await modal.GetByRole(AriaRole.Button, new () { Name = "Delete", Exact = true }).ClickAsync();

            await Expect(modal).ToContainTextAsync("Delete Quality Profile");
            await Expect(modal).ToContainTextAsync($"Are you sure you want to delete the quality profile '{DisposableProfile}'?");

            await TakeScreenshotAsync("profile_delete_confirm");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Delete", Exact = true }).ClickAsync();

            await Expect(ProfileCard(DisposableProfile)).ToHaveCountAsync(0);
            Assert.That(await ProfileAsync(DisposableProfile), Is.Null);
        }

        [Test]
        [Order(3)]
        public async Task Remote_Path_Mapping_Delete_Button_Opens_Confirmation()
        {
            await NavigateToAsync("/settings/downloadclients");

            var mapping = Page.Locator("div[class*='RemotePathMapping-remotePathMapping']").Filter(new () { HasText = MappingHost });
            await Expect(mapping).ToHaveCountAsync(1);

            await mapping.Locator("div[class*='RemotePathMapping-actions']").Locator("button, a").First.ClickAsync();

            var modal = Page.Locator("div[class*='modalContainer']");
            await Expect(modal).ToContainTextAsync("Edit Remote Path Mapping");
            await modal.GetByRole(AriaRole.Button, new () { Name = "Delete", Exact = true }).ClickAsync();

            await Expect(modal).ToContainTextAsync("Delete Remote Path Mapping");

            await TakeScreenshotAsync("remote_path_mapping_delete_confirm");

            await modal.GetByRole(AriaRole.Button, new () { Name = "Delete", Exact = true }).ClickAsync();

            await Expect(mapping).ToHaveCountAsync(0);
            Assert.That((await Api.GetAsync("remotepathmapping")).AsArray(), Is.Empty);
        }
    }
}
