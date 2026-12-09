using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NLog;
using NLog.Config;
using NLog.Targets;
using NUnit.Framework;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Test.Common;

namespace NzbDrone.Automation.Test
{
    [TestFixture]
    [AutomationTest]
    public abstract class AutomationTest : PageTest
    {
        private NzbDroneRunner _runner;
        protected string ApiKey => _runner?.ApiKey;

        /// <summary>JSON client for the throwaway instance, ready once the base fixture setup has run.</summary>
        protected GamarrApi Api { get; private set; }

        /// <summary>
        /// Where screenshots are written. Always under the test assembly's
        /// directory (not the process cwd) so the CI upload step has one
        /// known path to collect on every run.
        /// </summary>
        protected static string ScreenshotDirectory => Path.Combine(TestContext.CurrentContext.TestDirectory, "screenshots");
        protected List<string> ConsoleErrors { get; private set; } = new ();

        /// <summary>Every console message and page error of the current test, kept for failure diagnostics.</summary>
        protected List<string> ConsoleLog { get; private set; } = new ();
        protected const string BaseUrl = "http://localhost:6767";

        /// <summary>
        /// Mock metadata is enabled by default so tests work without network access.
        /// Override to false for tests that specifically need real API responses.
        /// </summary>
        protected virtual bool UseMockMetadata => true;

        public AutomationTest()
        {
            new StartupContext();

            // Fixtures run in parallel, so never edit the live configuration: build it, then swap it in.
            var configuration = new LoggingConfiguration();
            var consoleTarget = new ConsoleTarget { Layout = "${level}: ${message} ${exception}" };
            configuration.AddTarget(consoleTarget.GetType().Name, consoleTarget);
            configuration.LoggingRules.Add(new LoggingRule("*", NLog.LogLevel.Trace, consoleTarget));
            LogManager.Configuration = configuration;
        }

        public override BrowserNewContextOptions ContextOptions()
        {
            return new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = 1920, Height = 1080 },
                IgnoreHTTPSErrors = true
            };
        }

        [OneTimeSetUp]
        public async Task SmokeTestSetup()
        {
            _runner = new NzbDroneRunner(LogManager.GetCurrentClassLogger(), null);
            _runner.KillAll();

            // Configure mock metadata mode so tests work without network access
            _runner.UseMockMetadata = UseMockMetadata;
            _runner.MockDataPath = FindMockDataPath();

            // Forms auth must be enabled. /initialize.json (the SPA bootstrap fetch)
            // is gated by [Authorize(Policy = "UI")], which builds its policy off the
            // configured AuthenticationMethod. With "None", the scheme isn't registered
            // and the policy denies every request, so the SPA can never bootstrap.
            // With "Forms" the UI auth handler's "DisabledForLocalAddresses" bypass
            // kicks in for the loopback test traffic. This matches the last green CI
            // (SHA 264ea2be).
            _runner.Start(true);

            // Wait for server to be ready
            await Task.Delay(2000);

            Api = new GamarrApi(BaseUrl, _runner.ApiKey);
        }

        /// <summary>
        /// Attempts to find the mock data path relative to the test directory.
        /// </summary>
        private static string FindMockDataPath()
        {
            var testDir = TestContext.CurrentContext.TestDirectory;
            var possiblePaths = new[]
            {
                Path.Combine(testDir, "Files", "MockData"),
                Path.Combine(testDir, "..", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(testDir, "..", "..", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(testDir, "..", "..", "..", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(testDir, "..", "..", "src", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(testDir, "..", "..", "..", "src", "NzbDrone.Core.Test", "Files", "MockData"),
            };

            foreach (var path in possiblePaths)
            {
                var fullPath = Path.GetFullPath(path);
                if (Directory.Exists(fullPath))
                {
                    return fullPath;
                }
            }

            return null;
        }

        [SetUp]
        public async Task TestSetup()
        {
            ConsoleErrors.Clear();
            ConsoleLog.Clear();

            // Listen for console errors (but ignore certain expected errors)
            Page.Console += (_, msg) =>
            {
                ConsoleLog.Add($"{msg.Type}: {msg.Text}");

                if (msg.Type == "error")
                {
                    // Ignore React development warnings that come through as console errors
                    if (msg.Text.StartsWith("Warning:") || msg.Text.Contains("reactjs.org/link"))
                    {
                        return;
                    }

                    // Ignore 404 errors for external resources (media/covers may not always exist)
                    if (msg.Text.Contains("404") || msg.Text.Contains("Failed to load resource"))
                    {
                        return;
                    }

                    // Ignore React key warnings (common in dynamic lists)
                    if (msg.Text.Contains("same key") || msg.Text.Contains("\"key\""))
                    {
                        return;
                    }

                    // Ignore SignalR negotiation/connection errors. Under Forms auth in
                    // the test environment, the SignalR access_token query handshake is
                    // unreliable and falls back to the JS reconnect loop — non-fatal,
                    // pages still render. Real-time updates aren't part of the page-load
                    // smoke tests this fixture covers.
                    if (msg.Text.Contains("[signalR]") ||
                        msg.Text.Contains("HubConnection") ||
                        msg.Text.Contains("FailedToNegotiateWithServer") ||
                        msg.Text.Contains("Failed to complete negotiation"))
                    {
                        return;
                    }

                    ConsoleErrors.Add(msg.Text);
                }
            };

            // Set longer timeout for assertions (CI is slower)
            SetDefaultExpectTimeout(30000);

            // Listen for page errors (uncaught exceptions)
            Page.PageError += (_, error) =>
            {
                ConsoleLog.Add($"pageerror: {error}");
                ConsoleErrors.Add(error);
            };

            await Page.GotoAsync(BaseUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.Commit,
                Timeout = 60000
            });
            await WaitForNoSpinner();
        }

        [TearDown]
        public async Task TestTearDown()
        {
            // A failed test leaves what the browser saw: the page, its markup
            // and everything it logged, so the next run can say why.
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            {
                Directory.CreateDirectory(ScreenshotDirectory);
                var failedName = TestContext.CurrentContext.Test.Name;

                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ScreenshotDirectory, $"{failedName}_FAILED.png") });
                await File.WriteAllTextAsync(Path.Combine(ScreenshotDirectory, $"{failedName}_FAILED.html"), await Page.ContentAsync());
                await File.WriteAllLinesAsync(Path.Combine(ScreenshotDirectory, $"{failedName}_FAILED_console.txt"), ConsoleLog.Prepend($"url: {Page.Url}"));
            }

            if (ConsoleErrors.Count > 0)
            {
                Directory.CreateDirectory(ScreenshotDirectory);
                var screenshotPath = Path.Combine(ScreenshotDirectory, $"{TestContext.CurrentContext.Test.Name}_error_screenshot.png");
                await Page.ScreenshotAsync(new PageScreenshotOptions { Path = screenshotPath });
                Assert.Fail($"JavaScript errors detected:\n{string.Join("\n", ConsoleErrors)}");
            }
        }

        [OneTimeTearDown]
        public void SmokeTestTearDown()
        {
            Api?.Dispose();
            _runner?.KillAll();
        }

        protected async Task WaitForNoSpinner(int timeoutMs = 30000)
        {
            // Give the spinner time to appear
            await Task.Delay(200);

            try
            {
                // Wait for all spinners to be hidden (use .Nth(0) to avoid strict mode issues with multiple spinners)
                var spinners = Page.Locator(".followingBalls");
                var count = await spinners.CountAsync();

                for (var i = 0; i < count; i++)
                {
                    await spinners.Nth(i).WaitForAsync(new LocatorWaitForOptions
                    {
                        State = WaitForSelectorState.Hidden,
                        Timeout = timeoutMs
                    });
                }
            }
            catch (TimeoutException)
            {
                // Spinner might not exist, which is fine
            }
        }

        protected async Task NavigateToAsync(string path)
        {
            // vendor.js is ~20 MB — even reaching DOMContentLoaded requires Chromium to
            // download, parse, and execute the bundle. On CI runners that pushes past
            // Playwright's default 30s GotoAsync timeout. Use Commit (response received,
            // before parsing) and let WaitForNoSpinner gate "ready for assertions."
            await Page.GotoAsync($"{BaseUrl}{path}", new PageGotoOptions
            {
                WaitUntil = WaitUntilState.Commit,
                Timeout = 60000
            });
            await WaitForNoSpinner();
        }

        /// <summary>The closed dropdown of a form field, showing its selected value.</summary>
        protected ILocator Dropdown(ILocator form, string label)
        {
            return form.Locator("div[class*='FormGroup-group']")
                       .Filter(new () { Has = Page.GetByText(label, new () { Exact = true }) })
                       .Locator("button[class*='EnhancedSelectInput']");
        }

        protected ILocator DropdownOption(string option)
        {
            return Page.Locator("div[class*='EnhancedSelectInput-optionsContainer']").GetByText(option, new () { Exact = true });
        }

        protected async Task SelectAsync(ILocator form, string label, string option)
        {
            await Dropdown(form, label).ClickAsync();
            await DropdownOption(option).ClickAsync();
            await Expect(Dropdown(form, label)).ToContainTextAsync(option);
        }

        protected async Task TakeScreenshotAsync(string name)
        {
            // A screenshot that cannot be written is a failure: the images are
            // the point of these runs, so it is not swallowed.
            Directory.CreateDirectory(ScreenshotDirectory);

            var fixture = TestContext.CurrentContext.Test.ClassName?.Split('.').Last() ?? "Test";

            await Page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(ScreenshotDirectory, $"{fixture}_{name}.png")
            });
        }

        protected async Task ClickNavLinkAsync(string text)
        {
            // Use First() because sidebar may have parent + child links with same name
            await Page.GetByRole(AriaRole.Link, new () { Name = text }).First.ClickAsync();
            await WaitForNoSpinner();
        }

        protected Task AssertNoJavaScriptErrors()
        {
            Assert.That(ConsoleErrors, Is.Empty, $"JavaScript errors found: {string.Join(", ", ConsoleErrors)}");
            return Task.CompletedTask;
        }
    }
}
