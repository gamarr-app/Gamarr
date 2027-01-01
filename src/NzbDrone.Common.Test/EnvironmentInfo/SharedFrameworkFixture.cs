using System.IO;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Test.Common;

namespace NzbDrone.Common.Test.EnvironmentInfo
{
    [TestFixture]
    public class SharedFrameworkFixture : TestBase
    {
        private readonly string _appFolder = @"C:\gamarr\".AsOsAgnostic();
        private readonly string _runtimeAssembly = @"C:\dotnet\shared\Microsoft.NETCore.App\10.0.15\System.Private.CoreLib.dll".AsOsAgnostic();
        private readonly string _runtimeFolder = @"C:\dotnet\shared\Microsoft.NETCore.App\10.0.15".AsOsAgnostic();
        private readonly string _aspNetFolder = @"C:\dotnet\shared\Microsoft.AspNetCore.App\10.0.15".AsOsAgnostic();

        private string GivenDepsFiles()
        {
            return string.Join(
                ";",
                Path.Combine(_appFolder, "Gamarr.deps.json"),
                Path.Combine(_runtimeFolder, "Microsoft.NETCore.App.deps.json"),
                Path.Combine(_aspNetFolder, "Microsoft.AspNetCore.App.deps.json"));
        }

        [Test]
        public void should_watch_every_shared_framework_folder_but_not_the_app_folder()
        {
            SharedFramework.GetFolders(_runtimeAssembly, GivenDepsFiles(), _appFolder)
                           .Should()
                           .Equal(_runtimeFolder, _aspNetFolder);
        }

        [Test]
        public void should_watch_nothing_when_the_runtime_has_no_location()
        {
            SharedFramework.GetFolders(string.Empty, GivenDepsFiles(), _appFolder).Should().BeEmpty();
        }

        [Test]
        public void should_watch_nothing_when_the_runtime_is_bundled_with_the_app()
        {
            var runtimeAssembly = Path.Combine(_appFolder, "System.Private.CoreLib.dll");
            var depsFiles = Path.Combine(_appFolder, "Gamarr.deps.json");

            SharedFramework.GetFolders(runtimeAssembly, depsFiles, _appFolder).Should().BeEmpty();
        }

        [Test]
        public void should_be_missing_when_any_folder_is_gone()
        {
            var folders = new[] { _runtimeFolder, _aspNetFolder };

            SharedFramework.IsAnyMissing(folders, folder => folder != _aspNetFolder).Should().BeTrue();
        }

        [Test]
        public void should_not_be_missing_when_every_folder_is_there()
        {
            var folders = new[] { _runtimeFolder, _aspNetFolder };

            SharedFramework.IsAnyMissing(folders, folder => true).Should().BeFalse();
        }

        [Test]
        public void should_not_be_removed_for_the_running_process()
        {
            new SharedFramework().IsRemoved().Should().BeFalse();
        }
    }
}
