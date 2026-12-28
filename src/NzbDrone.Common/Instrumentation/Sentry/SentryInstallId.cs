using NzbDrone.Common.Extensions;
using Sentry;

namespace NzbDrone.Common.Instrumentation.Sentry
{
    // Stable, anonymous installation id, persisted in config.xml and pushed in
    // by ReconfigureLogging once the config file has been read. Until then we
    // fall back to the machine-derived token so early-boot events still carry
    // an id. Never log this value and never expose it in the API or the UI.
    internal sealed class SentryInstallId
    {
        public string Value { get; private set; }

        public string Current => Value.IsNullOrWhiteSpace() ? HashUtil.AnonymousToken() : Value;

        public void Set(string value)
        {
            if (value.IsNullOrWhiteSpace() || value == Value)
            {
                return;
            }

            Value = value;
            ApplyToScope();
        }

        private void ApplyToScope()
        {
            SentrySdk.ConfigureScope(scope =>
            {
                var id = Current;

                if (scope.User == null)
                {
                    scope.User = new SentryUser { Id = id };
                }
                else
                {
                    scope.User.Id = id;
                }

                scope.Contexts.App.Hash = id;
            });
        }
    }
}
