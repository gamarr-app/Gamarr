using System.Text.Json.Nodes;
using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Steam Deck and ProtonDB ratings of a PC game added through IGDB, which
    /// only knows the game's Steam app as a link.
    /// </summary>
    [TestFixture]
    [FlowAutomationTest]
    public class CompatibilityFlowsTest : AutomationTest
    {
        private const int Portal2 = 620;

        private int _gameId;
        private string _titleSlug;

        [OneTimeSetUp]
        public async Task SeedGame()
        {
            var library = Seed.NewTempFolder("library");
            await Seed.AddRootFolderAsync(Api, library);

            var formatId = await Seed.AddCustomFormatAsync(Api, Seed.FormatName, "GOG");
            var profileId = await Seed.AddQualityProfileAsync(Api, Seed.ProfileName, formatId);

            var added = await Seed.AddGameAsync(Api, "Portal 2", Portal2, "pc", library, profileId);
            _gameId = added["id"].GetValue<int>();
            _titleSlug = added["titleSlug"].GetValue<string>();
        }

        [Test]
        public async Task Details_Page_Shows_The_Ratings()
        {
            // They arrive with the metadata refresh that follows an add.
            var game = await GamarrApi.PollAsync<JsonNode>(
                () => Api.GetAsync($"game/{_gameId}"),
                g => g["compatibility"] != null,
                "the refresh to fetch the ratings",
                90);

            Assert.That(game["compatibility"]["steamDeck"].GetValue<string>(), Is.EqualTo("verified"));
            Assert.That(game["compatibility"]["protonDb"].GetValue<string>(), Is.EqualTo("platinum"));

            await NavigateToAsync($"/game/{_titleSlug}");

            await Expect(Page.GetByText("Steam Deck: Verified", new () { Exact = true })).ToBeVisibleAsync();

            var protonDb = Page.Locator("a[href='https://www.protondb.com/app/620']");
            await Expect(protonDb).ToHaveTextAsync("ProtonDB: Platinum");

            await TakeScreenshotAsync("ratings");
        }
    }
}
