using System;
using System.Net.Sockets;
using Npgsql;

namespace NzbDrone.Core.Datastore
{
    /// <summary>
    /// Says what is wrong with the user's PostgreSQL settings when a database could
    /// not be created or migrated because of them.
    /// </summary>
    public static class PostgresStartupErrors
    {
        // FluentMigrator wraps whatever the driver threw (UndeterminableConnectionException, or
        // a migration runner exception), so the Npgsql exception is never the one caught.
        public static NpgsqlException FindNpgsqlException(Exception exception)
        {
            for (var inner = exception; inner != null; inner = inner.InnerException)
            {
                if (inner is NpgsqlException npgsqlException)
                {
                    return npgsqlException;
                }
            }

            return null;
        }

        // Null when the failure cannot be attributed to the user's config, so that
        // the caller's own startup error reaches Sentry.
        public static PostgresConnectionException Explain(Exception exception, string connectionString, DatabaseType databaseType, string databaseKey)
        {
            var postgresException = databaseType == DatabaseType.PostgreSQL ? FindNpgsqlException(exception) : null;
            var message = postgresException == null ? null : GetPostgresConfigurationMessage(postgresException, connectionString, databaseKey);

            return message == null ? null : new PostgresConnectionException(message, exception);
        }

        private static string GetPostgresConfigurationMessage(NpgsqlException exception, string connectionString, string databaseKey)
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            var server = $"{builder.Host}:{builder.Port}";
            var postgresException = exception as PostgresException;

            // Client-side: Npgsql refused to even try because the server wants a password and none is set.
            // There is no SqlState, so the message is all there is to go on.
            var noPassword = postgresException == null &&
                             exception.Message.Contains("No password has been provided", StringComparison.Ordinal);

            if (noPassword)
            {
                return $"Gamarr could not log in to the PostgreSQL server at {server}: the server requires a password but none is set. " +
                       "Set PostgresPassword in config.xml or the GAMARR__POSTGRES__PASSWORD environment variable. " +
                       $"Also check PostgresUser (GAMARR__POSTGRES__USER), currently '{builder.Username}'.";
            }

            if (postgresException?.SqlState == PostgresErrorCodes.InvalidPassword ||
                postgresException?.SqlState == PostgresErrorCodes.InvalidAuthorizationSpecification)
            {
                return $"Gamarr could not log in to the PostgreSQL server at {server} as user '{builder.Username}': the server rejected the credentials ({postgresException.MessageText}). " +
                       "Check PostgresUser and PostgresPassword in config.xml, or the GAMARR__POSTGRES__USER and GAMARR__POSTGRES__PASSWORD environment variables.";
            }

            if (postgresException?.SqlState == PostgresErrorCodes.InvalidCatalogName)
            {
                return $"The PostgreSQL database '{builder.Database}' does not exist on the server at {server}. " +
                       $"Create it, or correct {databaseKey} in config.xml (GAMARR__POSTGRES__{databaseKey.Substring("Postgres".Length).ToUpperInvariant()} environment variable).";
            }

            if (postgresException == null && exception.InnerException is SocketException)
            {
                return $"Gamarr could not connect to the PostgreSQL server at {server} ({exception.InnerException.Message}). " +
                       "Check that the server is running and reachable, and check PostgresHost and PostgresPort in config.xml, " +
                       "or the GAMARR__POSTGRES__HOST and GAMARR__POSTGRES__PORT environment variables.";
            }

            return null;
        }
    }
}
