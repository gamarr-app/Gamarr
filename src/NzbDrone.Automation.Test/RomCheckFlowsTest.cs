using Microsoft.Playwright;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// The ROM Check page. The No-Intro catalogs are downloaded from the
    /// internet, which these runs do not have, so what can be checked here is
    /// that the page says so and that a check still runs to completion.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class RomCheckFlowsTest : AutomationTest
    {
        [Test]
        public async Task Rom_Check_Says_Why_It_Is_Empty_And_Runs()
        {
            await NavigateToAsync("/romcheck");

            var emptyState = Page.GetByText("No No-Intro catalog is loaded yet");
            await Expect(emptyState).ToBeVisibleAsync();

            await Page.GetByTitle("Check ROMs", new () { Exact = true }).ClickAsync();

            await GamarrApi.PollAsync(
                async () => (await Api.GetAsync("command")).AsArray()
                    .Where(c => c["name"].GetValue<string>() == "CheckRoms")
                    .Select(c => c["status"].GetValue<string>())
                    .FirstOrDefault(),
                status => status == "completed",
                "the ROM check to finish");

            await Expect(emptyState).ToBeVisibleAsync();
            await TakeScreenshotAsync("rom_check");
        }
    }
}
