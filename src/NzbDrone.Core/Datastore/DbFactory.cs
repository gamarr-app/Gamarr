using System;
using System.Data.Common;
using System.Data.SQLite;
using System.Net.Sockets;
using System.Threading;
using NLog;
using Npgsql;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Exceptions;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore
{
    public interface IDbFactory
    {
        IDatabase Create(MigrationType migrationType = MigrationType.Main);
        IDatabase Create(MigrationContext migrationContext);
    }

    public class DbFactory : IDbFactory
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(DbFactory));
        private readonly IMigrationController _migrationController;
        private readonly IConnectionStringFactory _connectionStringFactory;
        private readonly IDiskProvider _diskProvider;
        private readonly IRestoreDatabase _restoreDatabaseService;

        static DbFactory()
        {
            InitializeEnvironment();

            TableMapping.Map();
        }

        private static void InitializeEnvironment()
        {
            // Speed up sqlite3 initialization since we don't use the config file and can't rely on preloading.
            Environment.SetEnvironmentVariable("No_Expand", "true");
            Environment.SetEnvironmentVariable("No_SQLiteXmlConfigFile", "true");
            Environment.SetEnvironmentVariable("No_PreLoadSQLite", "true");
            Environment.SetEnvironmentVariable("No_SQLiteFunctions", "true");
        }

        public DbFactory(IMigrationController migrationController,
                         IConnectionStringFactory connectionStringFactory,
                         IDiskProvider diskProvider,
                         IRestoreDatabase restoreDatabaseService)
        {
            _migrationController = migrationController;
            _connectionStringFactory = connectionStringFactory;
            _diskProvider = diskProvider;
            _restoreDatabaseService = restoreDatabaseService;
        }

        public IDatabase Create(MigrationType migrationType = MigrationType.Main)
        {
            return Create(new MigrationContext(migrationType));
        }

        public IDatabase Create(MigrationContext migrationContext)
        {
            DatabaseConnectionInfo connectionInfo;

            switch (migrationContext.MigrationType)
            {
                case MigrationType.Main:
                    {
                        connectionInfo = _connectionStringFactory.MainDbConnection;
                        CreateMain(connectionInfo.ConnectionString, migrationContext, connectionInfo.DatabaseType);

                        break;
                    }

                case MigrationType.Log:
                    {
                        connectionInfo = _connectionStringFactory.LogDbConnection;
                        CreateLog(connectionInfo.ConnectionString, migrationContext, connectionInfo.DatabaseType);

                        break;
                    }

                default:
                    {
                        throw new ArgumentException("Invalid MigrationType");
                    }
            }

            var db = new Database(migrationContext.MigrationType.ToString(), () =>
            {
                DbConnection conn;

                if (connectionInfo.DatabaseType == DatabaseType.SQLite)
                {
                    conn = SQLiteFactory.Instance.CreateConnection();
                    conn.ConnectionString = connectionInfo.ConnectionString;
                }
                else
                {
                    conn = new NpgsqlConnection(connectionInfo.ConnectionString);
                }

                conn.Open();
                return conn;
            });

            return db;
        }

        private void CreateMain(string connectionString, MigrationContext migrationContext, DatabaseType databaseType)
        {
            try
            {
                _restoreDatabaseService.Restore();
                _migrationController.Migrate(connectionString, migrationContext, databaseType);
            }
            catch (SQLiteException e)
            {
                var fileName = _connectionStringFactory.GetDatabasePath(connectionString);

                if (OsInfo.IsOsx)
                {
                    throw new CorruptDatabaseException("Database file: {0} is corrupt, restore from backup if available. See: https://github.com/gamarr-app/Gamarr/wiki/faq#i-use-gamarr-on-a-mac-and-it-suddenly-stopped-working-what-happened", e, fileName);
                }

                throw new CorruptDatabaseException("Database file: {0} is corrupt, restore from backup if available. See: https://github.com/gamarr-app/Gamarr/wiki/faq#i-am-getting-an-error-database-disk-image-is-malformed", e, fileName);
            }
            catch (Exception e)
            {
                var postgresException = databaseType == DatabaseType.PostgreSQL ? FindNpgsqlException(e) : null;

                if (postgresException?.InnerException is SocketException)
                {
                    var retryCount = 3;

                    while (true)
                    {
                        Logger.Error(e, "Failure to connect to Postgres DB, {0} retries remaining", retryCount);

                        Thread.Sleep(5000);

                        try
                        {
                            _migrationController.Migrate(connectionString, migrationContext, databaseType);
                            return;
                        }
                        catch (Exception ex)
                        {
                            if (--retryCount > 0)
                            {
                                continue;
                            }

                            throw CreateStartupException(ex, connectionString, databaseType, "PostgresMainDb", "Error creating main database");
                        }
                    }
                }

                throw CreateStartupException(e, connectionString, databaseType, "PostgresMainDb", "Error creating main database");
            }
        }

        private void CreateLog(string connectionString, MigrationContext migrationContext, DatabaseType databaseType)
        {
            try
            {
                _migrationController.Migrate(connectionString, migrationContext, databaseType);
            }
            catch (SQLiteException e)
            {
                var fileName = _connectionStringFactory.GetDatabasePath(connectionString);

                Logger.Error(e, "Logging database is corrupt, attempting to recreate it automatically");

                try
                {
                    _diskProvider.DeleteFile(fileName + "-shm");
                    _diskProvider.DeleteFile(fileName + "-wal");
                    _diskProvider.DeleteFile(fileName + "-journal");
                    _diskProvider.DeleteFile(fileName);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Unable to recreate logging database automatically. It will need to be removed manually.");
                }

                _migrationController.Migrate(connectionString, migrationContext, databaseType);
            }
            catch (Exception e)
            {
                throw CreateStartupException(e, connectionString, databaseType, "PostgresLogDb", "Error creating log database");
            }
        }

        // FluentMigrator wraps whatever the driver threw (UndeterminableConnectionException, or
        // a migration runner exception), so the Npgsql exception is never the one caught.
        private static NpgsqlException FindNpgsqlException(Exception exception)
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

        private static GamarrStartupException CreateStartupException(Exception exception, string connectionString, DatabaseType databaseType, string databaseKey, string fallbackMessage)
        {
            var postgresException = databaseType == DatabaseType.PostgreSQL ? FindNpgsqlException(exception) : null;
            var message = postgresException == null ? null : GetPostgresConfigurationMessage(postgresException, connectionString, databaseKey);

            if (message == null)
            {
                // Not a failure we can attribute to the user's config: let it reach Sentry.
                return new GamarrStartupException(exception, fallbackMessage);
            }

            return new PostgresConnectionException(message, exception);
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
