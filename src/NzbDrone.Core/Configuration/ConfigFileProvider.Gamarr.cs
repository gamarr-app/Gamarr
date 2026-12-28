using System;
using System.Collections.Concurrent;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation;

namespace NzbDrone.Core.Configuration
{
    // What Radarr's provider does not do: the installation id, and falling back
    // instead of throwing on a config.xml value an enum does not have.
    public partial class ConfigFileProvider
    {
        private static readonly NLog.Logger Logger = NzbDroneLogger.GetLogger(typeof(ConfigFileProvider));

        private readonly ConcurrentDictionary<string, string> _warnedInvalidValues = new ConcurrentDictionary<string, string>();

        // Anonymous, stable identifier for this installation. Generated once and
        // persisted to config.xml so it survives container recreates, which would
        // otherwise change the machine-name derived token on every start.
        public string InstallId
        {
            get
            {
                var installId = GetValue("InstallId", GenerateInstallId());

                if (installId.IsNullOrWhiteSpace())
                {
                    installId = GenerateInstallId();
                    SetValue("InstallId", installId);
                }

                return installId;
            }
        }

        // A hand-edited config.xml with a value the enum doesn't have (e.g.
        // <AuthenticationRequired>Disabled</AuthenticationRequired>) used to throw
        // from every request's authorization handler, so the whole UI and API
        // answered 500. Fall back and say what the valid values are instead.
        private T GetValueEnum<T>(string key, T defaultValue, T invalidValue, bool persist)
        {
            var value = GetValue(key, defaultValue, persist);

            if (Enum.TryParse(typeof(T), value, true, out var parsed) && Enum.IsDefined(typeof(T), parsed))
            {
                return (T)parsed;
            }

            // AuthenticationMethod is read on every request: warn once per bad value, not per call.
            if (_warnedInvalidValues.TryGetValue(key, out var warned) && warned == value)
            {
                return invalidValue;
            }

            _warnedInvalidValues[key] = value;

            Logger.Warn("config.xml has '{0}' for {1}, which is not a valid value ({2}). Using {3}.",
                value,
                key,
                string.Join(", ", Enum.GetNames(typeof(T))),
                invalidValue);

            return invalidValue;
        }

        private string GenerateInstallId()
        {
            return Guid.NewGuid().ToString().Replace("-", "");
        }
    }
}
