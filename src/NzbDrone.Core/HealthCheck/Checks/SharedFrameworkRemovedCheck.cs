using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Localization;

namespace NzbDrone.Core.HealthCheck.Checks
{
    // Runs on the schedule too: .NET gets upgraded while we are running.
    public class SharedFrameworkRemovedCheck : HealthCheckBase
    {
        private readonly ISharedFramework _sharedFramework;

        public SharedFrameworkRemovedCheck(ISharedFramework sharedFramework, ILocalizationService localizationService)
            : base(localizationService)
        {
            _sharedFramework = sharedFramework;
        }

        public override HealthCheck Check()
        {
            if (!_sharedFramework.IsRemoved())
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Error,
                HealthCheckReason.SharedFrameworkRemoved,
                _localizationService.GetLocalizedString("SharedFrameworkRemovedHealthCheckMessage"),
                "#net-was-updated-while-gamarr-was-running");
        }
    }
}
