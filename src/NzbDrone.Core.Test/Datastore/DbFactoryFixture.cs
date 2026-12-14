using System;
using FluentAssertions;
using Moq;
using Npgsql;
using NUnit.Framework;
using NzbDrone.Common.Exceptions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Datastore.Migration.Framework;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore
{
    [TestFixture]
    public class DbFactoryFixture : CoreTest<DbFactory>
    {
        private const string ConnectionString = "Host=db.example;Port=5433;Username=gamarr;Database=gamarr-main;Password=secret";

        private void GivenMigrationFails(MigrationType migrationType, Exception inner)
        {
            var connection = new DatabaseConnectionInfo(DatabaseType.PostgreSQL, ConnectionString);

            Mocker.GetMock<IConnectionStringFactory>().SetupGet(x => x.MainDbConnection).Returns(connection);
            Mocker.GetMock<IConnectionStringFactory>().SetupGet(x => x.LogDbConnection).Returns(connection);

            // FluentMigrator surfaces driver failures wrapped in its own exception type.
            Mocker.GetMock<IMigrationController>()
                  .Setup(x => x.Migrate(It.IsAny<string>(), It.IsAny<MigrationContext>(), It.IsAny<DatabaseType>()))
                  .Throws(new InvalidOperationException("Unable to determine the connection", inner));
        }

        private static PostgresException Postgres(string sqlState)
        {
            return new PostgresException("failure", "FATAL", "FATAL", sqlState);
        }

        [Test]
        public void should_explain_missing_password_when_wrapped()
        {
            GivenMigrationFails(MigrationType.Main, new NpgsqlException("No password has been provided but the backend requires one (in SASL/SCRAM-SHA-256)"));

            var ex = Assert.Throws<PostgresConnectionException>(() => Subject.Create(MigrationType.Main));

            ex.Message.Should().Contain("PostgresPassword");
            ex.Message.Should().Contain("GAMARR__POSTGRES__PASSWORD");
            ex.Message.Should().Contain("db.example:5433");
            ex.Message.Should().NotContain("secret");
        }

        [TestCase(PostgresErrorCodes.InvalidPassword)]
        [TestCase(PostgresErrorCodes.InvalidAuthorizationSpecification)]
        public void should_explain_rejected_credentials(string sqlState)
        {
            GivenMigrationFails(MigrationType.Main, Postgres(sqlState));

            var ex = Assert.Throws<PostgresConnectionException>(() => Subject.Create(MigrationType.Main));

            ex.Message.Should().Contain("PostgresUser");
            ex.Message.Should().Contain("PostgresPassword");
            ex.Message.Should().NotContain("secret");
        }

        [Test]
        public void should_explain_missing_main_database()
        {
            GivenMigrationFails(MigrationType.Main, Postgres(PostgresErrorCodes.InvalidCatalogName));

            var ex = Assert.Throws<PostgresConnectionException>(() => Subject.Create(MigrationType.Main));

            ex.Message.Should().Contain("'gamarr-main'");
            ex.Message.Should().Contain("PostgresMainDb");
        }

        [Test]
        public void should_name_log_database_key_for_missing_log_database()
        {
            GivenMigrationFails(MigrationType.Log, Postgres(PostgresErrorCodes.InvalidCatalogName));

            var ex = Assert.Throws<PostgresConnectionException>(() => Subject.Create(MigrationType.Log));

            ex.Message.Should().Contain("PostgresLogDb");
        }

        [Test]
        public void should_keep_inner_exception_chain()
        {
            var inner = new NpgsqlException("No password has been provided but the backend requires one");
            GivenMigrationFails(MigrationType.Main, inner);

            var ex = Assert.Throws<PostgresConnectionException>(() => Subject.Create(MigrationType.Main));

            ex.InnerException.InnerException.Should().BeSameAs(inner);
        }

        [Test]
        public void should_not_hide_other_postgres_errors()
        {
            GivenMigrationFails(MigrationType.Main, Postgres(PostgresErrorCodes.SyntaxError));

            var ex = Assert.Throws<GamarrStartupException>(() => Subject.Create(MigrationType.Main));

            ex.Should().NotBeOfType<PostgresConnectionException>();
            ex.Message.Should().Contain("Error creating main database");
        }

        [Test]
        public void should_not_hide_non_postgres_errors()
        {
            GivenMigrationFails(MigrationType.Main, new NotImplementedException());

            var ex = Assert.Throws<GamarrStartupException>(() => Subject.Create(MigrationType.Main));

            ex.Should().NotBeOfType<PostgresConnectionException>();
        }
    }
}
