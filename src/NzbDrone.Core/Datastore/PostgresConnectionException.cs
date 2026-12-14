using System;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.Datastore
{
    /// <summary>
    /// The configured PostgreSQL server could not be used: it is unreachable, rejected the
    /// credentials, or does not have the configured database. All of these are fixed in the
    /// user's own config, so the message names what to check. Filtered from Sentry by type name.
    /// </summary>
    public class PostgresConnectionException : GamarrStartupException
    {
        public PostgresConnectionException(string message, Exception innerException)
            : base(innerException, message)
        {
        }
    }
}
