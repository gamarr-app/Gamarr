using System.Runtime.InteropServices;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Update;

namespace NzbDrone.Core.Test.Update
{
    [TestFixture]
    public class PackageRuntimeFixture
    {
        // Every runtime release.yml publishes a package for
        [TestCase(Os.Windows, Architecture.X64, "win-x64")]
        [TestCase(Os.Windows, Architecture.X86, "win-x86")]
        [TestCase(Os.Osx, Architecture.X64, "osx-x64")]
        [TestCase(Os.Osx, Architecture.Arm64, "osx-arm64")]
        [TestCase(Os.Linux, Architecture.X64, "linux-x64")]
        [TestCase(Os.Linux, Architecture.Arm, "linux-arm")]
        [TestCase(Os.Linux, Architecture.Arm64, "linux-arm64")]
        [TestCase(Os.LinuxMusl, Architecture.X64, "linux-musl-x64")]
        [TestCase(Os.LinuxMusl, Architecture.Arm64, "linux-musl-arm64")]
        public void should_name_the_published_package(Os os, Architecture architecture, string expected)
        {
            PackageRuntime.For(os, architecture).Should().Be(expected);
        }
    }
}
