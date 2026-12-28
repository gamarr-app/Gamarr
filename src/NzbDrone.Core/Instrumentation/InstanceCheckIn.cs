using System.Collections.Generic;
using System.Runtime.InteropServices;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Analytics;
using NzbDrone.Core.Configuration;
using Sentry;

namespace NzbDrone.Core.Instrumentation
{
    public interface IInstanceCheckIn
    {
        void Send();
    }

    public class InstanceCheckIn : IInstanceCheckIn
    {
        private readonly IConfigFileProvider _configFileProvider;
        private readonly IPlatformInfo _platformInfo;
        private readonly IAnalyticsService _analyticsService;
        private readonly IOsInfo _osInfo;

        public InstanceCheckIn(IConfigFileProvider configFileProvider,
                               IPlatformInfo platformInfo,
                               IAnalyticsService analyticsService,
                               IOsInfo osInfo)
        {
            _configFileProvider = configFileProvider;
            _platformInfo = platformInfo;
            _analyticsService = analyticsService;
            _osInfo = osInfo;
        }

        public void Send()
        {
            if (!_analyticsService.IsEnabled)
            {
                return;
            }

            // Record install context as a breadcrumb rather than a captured event.
            // Capturing it as an event made every startup show up as a Sentry issue
            // (logger=Telemetry, level=info), which polluted the issues view. As a
            // breadcrumb the data still rides along with any real error event from
            // this instance, but no synthetic issue is created on startup.
            SentrySdk.AddBreadcrumb(
                "instance.checkin",
                category: "Telemetry",
                level: BreadcrumbLevel.Info,
                data: new Dictionary<string, string>
                {
                    { "app_version", BuildInfo.Version.ToString() },
                    { "branch", _configFileProvider.Branch },
                    { "os", OsInfo.Os.ToString().ToLowerInvariant() },
                    { "os_name", _osInfo.FullName },
                    { "arch", RuntimeInformation.OSArchitecture.ToString() },
                    { "runtime", $"{PlatformInfo.PlatformName} {_platformInfo.Version}" },
                    { "is_containerized", _osInfo.IsContainerized.ToString() },
                    { "is_production", RuntimeInfo.IsProduction.ToString() },
                });
        }
    }
}
