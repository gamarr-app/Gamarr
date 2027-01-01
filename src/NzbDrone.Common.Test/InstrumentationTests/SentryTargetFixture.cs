using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using DryIoc;
using FluentAssertions;
using NLog;
using Npgsql;
using NUnit.Framework;
using NzbDrone.Common.Composition;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Exceptions;
using NzbDrone.Common.Http;
using NzbDrone.Common.Instrumentation.Sentry;
using NzbDrone.Core.Datastore;
using NzbDrone.Test.Common;
using Sentry;

namespace NzbDrone.Common.Test.InstrumentationTests
{
    [TestFixture]
    public class SentryTargetFixture : TestBase
    {
        private const string HttpUtilityAssemblyName = "System.Web.HttpUtility, Version=6.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51";

        private static readonly string[] SelfCapturingIntegrations =
        {
            "AppDomainUnhandledExceptionIntegration",
            "UnobservedTaskExceptionIntegration"
        };

        private SentryTarget _subject;

        private static LogLevel[] AllLevels = LogLevel.AllLevels.ToArray();
        private static LogLevel[] SentryLevels = LogLevel.AllLevels.Where(x => x >= LogLevel.Error).ToArray();
        private static LogLevel[] OtherLevels = AllLevels.Except(SentryLevels).ToArray();

        // TODO: SQLiteException filtering tests don't work on linux-86 and alpine customer Azure agents due to sqlite library not being loaded up, pass local
        private static Exception[] FilteredExceptions = new Exception[]
        {
            // new SQLiteException(SQLiteErrorCode.Locked, "database is locked"),
            new UnauthorizedAccessException(),
            new AggregateException(new Exception[]
            {
                new UnauthorizedAccessException(),
                new UnauthorizedAccessException()
            })
        };

        private static Exception[] NonFilteredExceptions = new Exception[]
        {
            // new SQLiteException(SQLiteErrorCode.Error, "it's borked"),
            new AggregateException(new Exception[]
            {
                new UnauthorizedAccessException(),
                new NotImplementedException()
            })
        };

        [SetUp]
        public void Setup()
        {
            _subject = new SentryTarget("https://aaaaaaaaaaaaaaaaaaaaaaaaaa@sentry.io/111111", Mocker.GetMock<IAppFolderInfo>().Object);
        }

        private LogEventInfo GivenLogEvent(LogLevel level, Exception ex, string message)
        {
            return LogEventInfo.Create(level, "SentryTest", ex, CultureInfo.InvariantCulture, message);
        }

        [Test]
        [TestCaseSource("AllLevels")]
        public void log_without_error_is_not_sentry_event(LogLevel level)
        {
            _subject.IsSentryMessage(GivenLogEvent(level, null, "test")).Should().BeFalse();
        }

        [Test]
        [TestCaseSource("SentryLevels")]
        public void error_or_worse_with_exception_is_sentry_event(LogLevel level)
        {
            _subject.IsSentryMessage(GivenLogEvent(level, new Exception(), "test")).Should().BeTrue();
        }

        [Test]
        [TestCaseSource("OtherLevels")]
        public void less_than_error_with_exception_is_not_sentry_event(LogLevel level)
        {
            _subject.IsSentryMessage(GivenLogEvent(level, new Exception(), "test")).Should().BeFalse();
        }

        [Test]
        [TestCaseSource("FilteredExceptions")]
        public void should_filter_event_for_filtered_exception_types(Exception ex)
        {
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        [TestCaseSource("NonFilteredExceptions")]
        public void should_not_filter_event_for_filtered_exception_types(Exception ex)
        {
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeTrue();
        }

        [Test]
        [TestCaseSource("FilteredExceptions")]
        public void should_not_filter_event_for_filtered_exception_types_if_filtering_disabled(Exception ex)
        {
            _subject.FilterEvents = false;
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeTrue();
        }

        [Test]
        [TestCaseSource(typeof(SentryTarget), "FilteredExceptionMessages")]
        [TestCaseSource(typeof(SentryExceptionFilter), "FilteredExceptionMessages")]
        public void should_filter_event_for_filtered_exception_messages(string message)
        {
            var log = GivenLogEvent(LogLevel.Error, new Exception("aaaaaaa" + message + "bbbbbbb"), "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [TestCase("A message that isn't filtered")]
        [TestCase("Error")]
        public void should_not_filter_event_for_exception_messages_that_are_not_filtered(string message)
        {
            var log = GivenLogEvent(LogLevel.Error, new Exception(message), "test");
            _subject.IsSentryMessage(log).Should().BeTrue();
        }

        [TestCaseSource(typeof(SentryTarget), "FilteredExceptionMessages")]
        [TestCaseSource(typeof(SentryExceptionFilter), "FilteredExceptionMessages")]
        public void should_filter_event_for_filtered_exception_messages_on_inner_exception(string message)
        {
            var log = GivenLogEvent(LogLevel.Error, new Exception("outer", new Exception("aaaaaaa" + message + "bbbbbbb")), "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_proxy_tunnel_407_exception()
        {
            var ex = new HttpRequestException(HttpRequestError.ProxyTunnelError, "The proxy tunnel request to proxy 'http://gluetun:8888/' failed with status code '407'.");
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_socks_authentication_failure_exception()
        {
            var ex = new HttpRequestException("Failed to authenticate with the SOCKS server");
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_proxy_tunnel_407_exception_nested_as_inner_exception()
        {
            var ex = new Exception("outer", new HttpRequestException(HttpRequestError.ProxyTunnelError, "The proxy tunnel request to proxy 'http://gluetun:8888/' failed with status code '407'."));
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_connection_reset_by_peer_wrapped_in_a_http_request_exception()
        {
            // The exact chain a download client or indexer dropping an established
            // connection produces on Linux/macOS: only the innermost SocketException
            // names the cause, the outer message is the generic
            // "An error occurred while sending the request."
            var socketException = new SocketException((int)SocketError.ConnectionReset, "Connection reset by peer");
            var ioException = new IOException("Unable to read data from the transport connection: Connection reset by peer.", socketException);
            var ex = new HttpRequestException("An error occurred while sending the request.", ioException);

            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_network_share_host_is_down()
        {
            Assume.That(OperatingSystem.IsWindows(), Is.False);

            var ex = new ErrnoIOException("Host is down : '/nas-share/Some Game/fg-01.bin'", OperatingSystem.IsMacOS() ? 64 : 112);
            var log = GivenLogEvent(LogLevel.Error, ex, "Failed to properly rollback the file move");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_io_exception_that_only_mentions_host_is_down()
        {
            var ex = new IOException("Host is down : '/nas-share/Some Game/fg-01.bin'");
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [TestCase(SocketError.ConnectionRefused)]
        [TestCase(SocketError.HostUnreachable)]
        [TestCase(SocketError.NetworkUnreachable)]
        [TestCase(SocketError.HostNotFound)]
        [TestCase(SocketError.TryAgain)]
        [TestCase(SocketError.ConnectionReset)]
        [TestCase(SocketError.Shutdown)]
        public void should_filter_event_for_environmental_socket_errors(SocketError error)
        {
            var ex = new HttpRequestException(HttpRequestError.ConnectionError, "An error occurred while sending the request.", new SocketException((int)error));
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_broken_pipe_on_a_socket()
        {
            var io = new IOException("Unable to write data to the transport connection: Broken pipe.", new SocketException((int)SocketError.Shutdown));
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, io, "test")).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_exception_whose_text_mentions_a_socket_failure()
        {
            var ex = new InvalidOperationException("Connection refused by our own validator");
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_not_filter_event_for_unrelated_socket_error()
        {
            var ex = new SocketException((int)SocketError.AccessDenied);
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_filter_event_for_disposed_container()
        {
            var container = new Container();
            container.Dispose();

            var ex = Assert.Catch<Exception>(() => container.Resolve<string>());
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_text_saying_container_is_disposed()
        {
            var ex = new InvalidOperationException("Container is disposed");
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_filter_event_for_windows_access_denied_io_exception()
        {
            var ex = new IOException("Access to the path 'C:\\Gamarr\\de-DE' is denied.", unchecked((int)0x80070005));
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_other_io_exception()
        {
            var ex = new IOException("Disk exploded", unchecked((int)0x80070020));
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_filter_event_for_directory_not_found_thrown_by_the_runtime()
        {
            var ex = Assert.Throws<DirectoryNotFoundException>(() => Directory.GetFiles(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())));
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_directory_not_found_we_threw_ourselves()
        {
            Exception ex = null;

            try
            {
                throw new DirectoryNotFoundException("Game folder path does not exist: /bad/path");
            }
            catch (Exception e)
            {
                ex = e;
            }

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_filter_event_for_directory_not_found_marked_environmental()
        {
            var ex = new EnvironmentalDirectoryNotFoundException();
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_app_folder_not_writable()
        {
            var ex = new AppFolderNotWritableException("AppFolder {0} is not writable", "/config");
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Fatal, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_other_startup_failures()
        {
            var ex = new GamarrStartupException("Something else broke");
            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Fatal, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_filter_event_for_postgres_connection_exception_by_type_name()
        {
            // The type lives in Core, so SentryTarget can only match it by name.
            var ex = new PostgresConnectionException("Gamarr failed to start: wrong password", new NpgsqlException("No password has been provided"));

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Fatal, ex, "test")).Should().BeFalse();
        }

        [TestCase(PostgresErrorCodes.InvalidPassword)]
        [TestCase(PostgresErrorCodes.InvalidAuthorizationSpecification)]
        public void should_filter_event_for_postgres_bad_credentials(string sqlState)
        {
            var ex = new PostgresException("password authentication failed", "FATAL", "FATAL", sqlState);

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_other_postgres_errors()
        {
            var ex = new PostgresException("syntax error", "ERROR", "ERROR", PostgresErrorCodes.SyntaxError);

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_report_aggregate_holding_a_real_bug_next_to_a_transient_npgsql_exception()
        {
            var agg = new AggregateException(
                new NpgsqlException("timeout", new TimeoutException()),
                new NotImplementedException());

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, agg, "test")).Should().BeTrue();
        }

        [Test]
        public void should_filter_aggregate_of_only_transient_npgsql_exceptions()
        {
            var agg = new AggregateException(
                new NpgsqlException("timeout", new TimeoutException()),
                new NpgsqlException("timeout", new TimeoutException()));

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, agg, "test")).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_for_http_timeout_wrapped_in_a_web_exception()
        {
            // The chain an indexer's .torrent download timing out produces:
            // ManagedHttpDispatcher wraps the TaskCanceledException in a WebException.
            var socketException = new SocketException((int)SocketError.OperationAborted, "Operation canceled");
            var ioException = new IOException("Unable to read data from the transport connection: Operation canceled.", socketException);
            var canceled = new TaskCanceledException("The operation was canceled.", ioException);
            var ex = new WebException("Http request timed out", canceled, WebExceptionStatus.Timeout, null);

            var log = GivenLogEvent(LogLevel.Error, ex, "Downloading torrent file for game 'test' failed");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        private static HttpException GivenHttpException(HttpStatusCode statusCode)
        {
            var request = new HttpRequest("https://indexer.example.com/api");

            return new HttpException(request, new HttpResponse(request, new HttpHeader(), string.Empty, statusCode));
        }

        [TestCase(HttpStatusCode.Unauthorized)]
        [TestCase(HttpStatusCode.Forbidden)]
        [TestCase(HttpStatusCode.PaymentRequired)]
        [TestCase(HttpStatusCode.ProxyAuthenticationRequired)]
        public void should_filter_event_for_http_exceptions_caused_by_user_configuration(HttpStatusCode statusCode)
        {
            var log = GivenLogEvent(LogLevel.Error, GivenHttpException(statusCode), "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [TestCase(HttpStatusCode.InternalServerError)]
        [TestCase(HttpStatusCode.BadGateway)]
        [TestCase(HttpStatusCode.ServiceUnavailable)]
        [TestCase(HttpStatusCode.GatewayTimeout)]
        public void should_filter_event_for_http_exceptions_where_the_remote_server_faulted(HttpStatusCode statusCode)
        {
            var log = GivenLogEvent(LogLevel.Error, GivenHttpException(statusCode), "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [TestCase(HttpStatusCode.BadRequest)]
        [TestCase(HttpStatusCode.NotFound)]
        public void should_not_filter_event_for_other_http_exceptions(HttpStatusCode statusCode)
        {
            var log = GivenLogEvent(LogLevel.Error, GivenHttpException(statusCode), "test");
            _subject.IsSentryMessage(log).Should().BeTrue();
        }

        [TestCase(HttpStatusCode.BadRequest)]
        [TestCase(HttpStatusCode.NotFound)]
        [TestCase(HttpStatusCode.MethodNotAllowed)]
        public void should_filter_event_for_4xx_from_download_client(HttpStatusCode statusCode)
        {
            var ex = new DownloadClientException("Unable to connect to SABnzbd", GivenHttpException(statusCode));
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_download_client_exception_without_http_cause()
        {
            var ex = new DownloadClientException("Unexpected response", new InvalidOperationException("boom"));
            var log = GivenLogEvent(LogLevel.Error, ex, "test");
            _subject.IsSentryMessage(log).Should().BeTrue();
        }

        // Stand-in: the filter matches on type name, and this project can't reference Core.
        private class DownloadClientException : Exception
        {
            public DownloadClientException(string message, Exception inner)
                : base(message, inner)
            {
            }
        }

        [Test]
        public void should_filter_event_for_wrapped_http_exception_caused_by_user_configuration()
        {
            var log = GivenLogEvent(LogLevel.Error, new Exception("Failed to fetch releases", GivenHttpException(HttpStatusCode.Forbidden)), "test");
            _subject.IsSentryMessage(log).Should().BeFalse();
        }

        // Stand-ins: the filter matches on type name, and this project can't reference Core.
        private class InvalidNzbException : Exception
        {
            public InvalidNzbException(string message)
                : base(message)
            {
            }
        }

        private class IndexerNzbErrorException : InvalidNzbException
        {
            public IndexerNzbErrorException(string message)
                : base(message)
            {
            }
        }

        [Test]
        public void should_filter_event_for_indexer_error_document_wrapped_in_a_failed_grab()
        {
            var ex = new Exception("Invalid NZB: Contains indexer error: 300 - No such file", new IndexerNzbErrorException("Invalid NZB: Contains indexer error: 300 - No such file"));

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeFalse();
        }

        [Test]
        public void should_not_filter_event_for_an_nzb_that_could_not_be_parsed()
        {
            var ex = new Exception("Invalid NZB: Unable to parse [x]", new InvalidNzbException("Invalid NZB: Unable to parse [x]"));

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_filter_event_when_the_port_is_already_in_use()
        {
            // Kestrel reports this as IOException -> AddressInUseException -> SocketException.
            // The stand-in stands in because the filter matches on type name, so the test
            // needs no reference to Microsoft.AspNetCore.Connections.
            var ex = new IOException(
                "Failed to bind to address http://[::]:6767: address already in use.",
                new AddressInUseException("Address in use", new SocketException(48)));

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "Hosting failed to start")).Should().BeFalse();
        }

        [Test]
        public void should_filter_event_when_the_os_lacks_a_native_export()
        {
            // DataProtection's key ring read on a Windows build missing crypt32!CryptProtectMemory.
            var ex = new EntryPointNotFoundException("Entry point was not found.");

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "An error occurred while reading the key ring.")).Should().BeFalse();
        }

        [TestCase("Release-dev", false)]
        [TestCase("Debug-dev", false)]
        [TestCase("Release-nightly", true)]
        [TestCase("Release-stable", true)]
        public void should_report_missing_platform_assembly_only_from_official_builds(string branch, bool reported)
        {
            var ex = new MissingPlatformAssemblyException(
                "Required assembly 'Gamarr.Windows.dll' is missing from 'C:\\build\\'. " +
                "If this is a self-built package, build with -p:Platform=Windows.",
                "Gamarr.Windows.dll");

            SentryExceptionFilter.IsSelfBuiltMissingAssembly(ex, branch).Should().Be(!reported);
        }

        [Test]
        public void should_not_treat_other_missing_files_as_self_built_assembly()
        {
            SentryExceptionFilter.IsSelfBuiltMissingAssembly(new FileNotFoundException("Could not find file 'config.xml'"), "Release-dev").Should().BeFalse();
        }

        [Test]
        public void should_not_treat_plain_file_not_found_with_matching_text_as_self_built_assembly()
        {
            var ex = new FileNotFoundException("Required assembly 'Gamarr.Windows.dll' is missing");

            SentryExceptionFilter.IsSelfBuiltMissingAssembly(ex, "Release-dev").Should().BeFalse();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void should_drop_failed_assembly_load_only_when_the_framework_was_removed(bool removed)
        {
            var ex = new FileNotFoundException("Could not load file or assembly", HttpUtilityAssemblyName);
            Mocker.GetMock<ISharedFramework>().Setup(s => s.IsRemoved()).Returns(removed);

            SentryExceptionFilter.IsFromRemovedFramework(ex, Mocker.GetMock<ISharedFramework>().Object).Should().Be(removed);
        }

        [Test]
        public void should_not_drop_missing_data_file_when_the_framework_was_removed()
        {
            var ex = new FileNotFoundException("Could not find file", "/config/config.xml");
            Mocker.GetMock<ISharedFramework>().Setup(s => s.IsRemoved()).Returns(true);

            SentryExceptionFilter.IsFromRemovedFramework(ex, Mocker.GetMock<ISharedFramework>().Object).Should().BeFalse();
        }

        [Test]
        public void should_report_failed_assembly_load_while_the_framework_is_there()
        {
            var ex = new FileNotFoundException("Could not load file or assembly", HttpUtilityAssemblyName);

            _subject.IsSentryMessage(GivenLogEvent(LogLevel.Error, ex, "test")).Should().BeTrue();
        }

        [Test]
        public void should_not_let_the_sdk_capture_exceptions_past_the_filters()
        {
            var options = new SentryOptions();
            IntegrationNames(options).Should().Contain(SelfCapturingIntegrations);

            SentryTarget.CaptureOnlyThroughLogger(options);

            IntegrationNames(options).Should().NotContain(SelfCapturingIntegrations);
        }

        // The SDK keeps its integration list internal.
        private static List<string> IntegrationNames(SentryOptions options)
        {
            var property = typeof(SentryOptions).GetProperty("Integrations", BindingFlags.Instance | BindingFlags.NonPublic);

            return ((IEnumerable)property.GetValue(options)).Cast<object>().Select(x => x.GetType().Name).ToList();
        }

        private class ErrnoIOException : IOException
        {
            public ErrnoIOException(string message, int errno)
                : base(message, errno)
            {
            }
        }

        private class EnvironmentalDirectoryNotFoundException : DirectoryNotFoundException, IEnvironmentalException
        {
        }

        private class AddressInUseException : Exception
        {
            public AddressInUseException(string message, Exception innerException)
                : base(message, innerException)
            {
            }
        }
    }
}
