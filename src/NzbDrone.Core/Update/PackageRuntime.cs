using System;
using System.Runtime.InteropServices;
using NzbDrone.Common.EnvironmentInfo;

namespace NzbDrone.Core.Update
{
    /// <summary>
    /// The runtime part of a release package's name (Gamarr.{version}.{runtime}.tar.gz).
    /// Not RuntimeInformation.RuntimeIdentifier: that names the platform the installed .NET
    /// was built for, so a distribution's own .NET reports "ubuntu.26.04-x64", which no
    /// package is named after.
    /// </summary>
    public static class PackageRuntime
    {
        public static string Current => For(OsInfo.Os, RuntimeInformation.ProcessArchitecture);

        public static string For(Os os, Architecture architecture)
        {
            var platform = os switch
            {
                Os.Windows => "win",
                Os.Osx => "osx",
                Os.Linux => "linux",
                Os.LinuxMusl => "linux-musl",
                Os.Bsd => "freebsd",
                _ => throw new ArgumentOutOfRangeException(nameof(os), os, null)
            };

            return $"{platform}-{architecture.ToString().ToLowerInvariant()}";
        }
    }
}
