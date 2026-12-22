using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using DryIoc;
using NLog;
using NLog.Common;
using NLog.Targets;
using Npgsql;
using NzbDrone.Common.Composition;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Exceptions;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using Sentry;

namespace NzbDrone.Common.Instrumentation.Sentry
{
    [Target("Sentry")]
    public class SentryTarget : TargetWithLayout
    {
        // don't report uninformative SQLite exceptions
        // busy/locked are benign https://forums.sonarr.tv/t/owin-sqlite-error-5-database-is-locked/5423/11
        // The others will be user configuration problems and silt up Sentry
        private static readonly HashSet<SQLiteErrorCode> FilteredSQLiteErrors = new HashSet<SQLiteErrorCode>
        {
            SQLiteErrorCode.Busy,
            SQLiteErrorCode.Locked,
            SQLiteErrorCode.Perm,
            SQLiteErrorCode.ReadOnly,
            SQLiteErrorCode.IoErr,
            SQLiteErrorCode.Corrupt,
            SQLiteErrorCode.Full,
            SQLiteErrorCode.CantOpen,
            SQLiteErrorCode.Auth
        };

        private static readonly HashSet<string> FilteredPostgresErrorCodes = new HashSet<string>
        {
            PostgresErrorCodes.OutOfMemory,
            PostgresErrorCodes.TooManyConnections,
            PostgresErrorCodes.DiskFull,
            PostgresErrorCodes.ProgramLimitExceeded,

            // Wrong or missing credentials for the user's own Postgres server
            PostgresErrorCodes.InvalidPassword,
            PostgresErrorCodes.InvalidAuthorizationSpecification
        };

        // Exceptions defined in assemblies Common cannot reference (Core, Host,
        // and Kestrel, which Common has no dependency on), so the only handle is
        // the type name. Everything Common can reference is matched by real type in
        // IsFilteredByType instead.
        private static readonly HashSet<string> FilteredExceptionTypeNames = new HashSet<string>
        {
            // Core: filter people stuck in boot loops
            "CorruptDatabaseException",

            // Core: the user's Postgres server is unreachable, rejected the credentials
            // (including no password set) or lacks the configured database. Fixed in
            // config.xml / GAMARR__POSTGRES__*, and the message says which key.
            "PostgresConnectionException",

            // Kestrel (not referenced by Common): the configured port is already
            // taken (a second instance, an unrelated app on 6767, or a container
            // restarting faster than the old one releases the socket).
            // ConsoleApp already explains this at the console; Kestrel logging it
            // too just crash-loops into Sentry.
            "AddressInUseException",

            // Host: filter SingleInstance Termination Exceptions
            "TerminateApplicationException",

            // Core: the user's download client refused a grab (bad NZB/torrent,
            // client-side limits) - surfaced in the UI, not an app bug
            "DownloadClientRejectedReleaseException",

            // Core: the download client is switched off, unreachable or behind a
            // broken reverse proxy - environmental, and already surfaced as a
            // health check
            "DownloadClientUnavailableException",

            // Core: wrong username/password/API key for the download client
            "DownloadClientAuthenticationException",

            // Core: the indexer sent its own error document (grab limit, release
            // removed, bad key) where the NZB should be. Shown on the failed grab;
            // NZBs we fail to parse stay reported as plain InvalidNzbException.
            "IndexerNzbErrorException",

            // Kestrel (not referenced by Common): thrown from its own request-body
            // reader when the client disconnects mid-read (e.g.
            // BufferingMiddleware.EnableBuffering awaiting a body that never
            // finishes arriving). Nothing in our code produces it.
            "BadHttpRequestException"
        };

        // Errors from the socket layer that mean "the other end or the network
        // between us is not behaving": user setup, not code.
        private static readonly HashSet<SocketError> FilteredSocketErrors = new HashSet<SocketError>
        {
            // Service down, host renamed, DNS broken
            SocketError.ConnectionRefused,
            SocketError.HostUnreachable,
            SocketError.NetworkUnreachable,
            SocketError.HostNotFound,
            SocketError.TryAgain,
            SocketError.HostDown,

            // The peer (download client, indexer, reverse proxy, a browser
            // streaming a static asset) dropped an established connection.
            // Broken pipe (EPIPE) maps to Shutdown.
            SocketError.ConnectionReset,
            SocketError.ConnectionAborted,
            SocketError.Shutdown
        };

        // errno values carried in IOException.HResult on Unix, for a network share
        // (SMB/NFS mount of a NAS) that dropped while we read or wrote a file on it:
        // EHOSTDOWN, and EAGAIN ("Resource temporarily unavailable"). The numbers
        // differ between Linux and macOS.
        private static readonly int ErrnoHostDown = OperatingSystem.IsMacOS() ? 64 : 112;
        private static readonly int ErrnoWouldBlock = OperatingSystem.IsMacOS() ? 35 : 11;

        private static bool IsFilteredByType(Exception ex)
        {
            // Cancellation is cooperative and expected: shutting the host down, a
            // browser hanging up mid-request, a resilience pipeline timing out
            // (TaskCanceledException, an outbound HTTP timeout, is a subclass).
            if (ex is OperationCanceledException)
            {
                return true;
            }

            // UnauthorizedAccessExceptions will just be user configuration issues
            if (ex is UnauthorizedAccessException)
            {
                return true;
            }

            // Windows reports ERROR_ACCESS_DENIED from RemoveDirectory/CreateFile as a
            // plain IOException (HResult 0x80070005), not an UnauthorizedAccessException,
            // when something else holds the folder open (Explorer, antivirus, the
            // indexer, a shell cd'd into it). Seen from the updater's EmptyFolder on
            // the install dir. Same cause as above: the user's machine.
            if (ex is IOException && !(ex is FileNotFoundException) && ex.HResult == unchecked((int)0x80070005))
            {
                return true;
            }

            // A native export missing from the host OS (seen: crypt32's
            // CryptProtectMemory on a Windows Insider build, called from inside
            // ASP.NET Core DataProtection). Nothing we ship can supply it.
            if (ex is EntryPointNotFoundException)
            {
                return true;
            }

            // A remote server (indexer, Prowlarr, etc.) told us to back off
            if (ex is TooManyRequestsException)
            {
                return true;
            }

            // A request that arrived after the DI container was disposed, i.e. in the
            // window between shutdown starting and Kestrel stopping.
            if (ex is ContainerException ce && ce.Error == Error.ContainerIsDisposed)
            {
                return true;
            }

            if (ex is ObjectDisposedException ode && ode.ObjectName == "Container")
            {
                return true;
            }

            // Exceptions we raise ourselves and mark as always being the user's
            // environment or configuration (root folder gone, config folder not
            // writable) rather than a Gamarr fault.
            if (ex is IEnvironmentalException)
            {
                return true;
            }

            // A missing directory is the user's configuration (root folder gone,
            // share unmounted) when the runtime itself reports it. One thrown from
            // our own code is a path we built, which may be a bug, so it reports.
            if (ex is DirectoryNotFoundException && IsThrownByTheRuntime(ex))
            {
                return true;
            }

            if (ex is SocketException socketEx && FilteredSocketErrors.Contains(socketEx.SocketErrorCode))
            {
                return true;
            }

            if (ex is HttpRequestException httpRequestEx &&
                (httpRequestEx.HttpRequestError == HttpRequestError.ConnectionError ||
                 httpRequestEx.HttpRequestError == HttpRequestError.NameResolutionError ||

                 // The user's own HTTP/SOCKS proxy rejecting or failing our outbound call
                 // (e.g. a 407 because no/bad credentials are set in Gamarr's proxy
                 // settings): their setup, and already surfaced by ProxyCheck.
                 httpRequestEx.HttpRequestError == HttpRequestError.ProxyTunnelError))
            {
                return true;
            }

            if (ex is IOException && !OperatingSystem.IsWindows() &&
                (ex.HResult == ErrnoHostDown || ex.HResult == ErrnoWouldBlock))
            {
                return true;
            }

            return false;
        }

        private static bool IsThrownByTheRuntime(Exception ex)
        {
            var assemblyName = ex.TargetSite?.DeclaringType?.Assembly.GetName().Name;

            return assemblyName != null &&
                   (assemblyName.StartsWith("System.", StringComparison.Ordinal) ||
                    assemblyName.StartsWith("Microsoft.", StringComparison.Ordinal));
        }

        // Remote services reject us for reasons that are always the user's configuration
        // (bad/expired API key, IP not whitelisted, account not on the required tier).
        // ProxyAuthenticationRequired (407) is the user's own HTTP proxy rejecting our
        // outbound call because they haven't set credentials for it in Gamarr's proxy
        // settings — already surfaced to them by ProxyCheck.
        private static readonly HashSet<HttpStatusCode> FilteredHttpStatusCodes = new HashSet<HttpStatusCode>
        {
            HttpStatusCode.Unauthorized,
            HttpStatusCode.Forbidden,
            HttpStatusCode.PaymentRequired,
            HttpStatusCode.ProxyAuthenticationRequired
        };

        // HttpException is only ever thrown for calls Gamarr made *out* to someone else
        // (indexer, Prowlarr, download client, metadata server). A 5xx means that remote
        // service faulted, which we can't fix and which drowns out real bugs.
        private static bool IsFilteredHttpStatusCode(HttpStatusCode statusCode)
        {
            return FilteredHttpStatusCodes.Contains(statusCode) || (int)statusCode >= 500;
        }

        // Text matching is the last resort, only for third-party or cross-assembly
        // failures that expose no typed handle. Each entry says why.
        public static readonly List<string> FilteredExceptionMessages = new List<string>
        {
            // Jackett's IndexerException surfaces only as text inside a wrapping
            // exception; its assembly is not ours and not referenced.
            "Jackett.Common.IndexerException",

            // openflixr's permissions breakage reaches us as a plain Exception whose
            // message names the install; there is no type or code to key on.
            "openflixr",

            // Windows install with Gamarr's binaries inside its own data folder.
            // Thrown as UpdateFailedException from Core (not referenceable here) and
            // it carries no error code. The updater refuses on purpose and the UI
            // shows the reason; it's the user's layout, not a code fault.
            "which will cause data lost during the upgrade",
            "An update replaces the program folder, which would delete your settings",

            // The logging pipeline itself failing, not the thing being logged. On
            // Windows service installs Kestrel's EventLog sink throws through
            // shutdown once the event log handle is torn down; the wrapper is a
            // plain exception with no typed handle.
            "An error occurred while writing to logger(s)",

            // SOCKS proxy failures from the SOCKS connector are plain
            // HttpRequestExceptions with HttpRequestError.Unknown, so only the text
            // names the cause. The user's own proxy, surfaced by ProxyCheck.
            "Failed to authenticate with the SOCKS server",
            "SOCKS server failed to connect to the destination"
        };

        // exception types in this list will additionally have the exception message added to the
        // sentry fingerprint.  Make sure that this message doesn't vary by exception
        // (e.g. containing a path or a url) so that the sentry grouping is sensible
        private static readonly HashSet<string> IncludeExceptionMessageTypes = new HashSet<string>
        {
            "SQLiteException"
        };

        private static readonly IDictionary<LogLevel, SentryLevel> LoggingLevelMap = new Dictionary<LogLevel, SentryLevel>
        {
            { LogLevel.Debug, SentryLevel.Debug },
            { LogLevel.Error, SentryLevel.Error },
            { LogLevel.Fatal, SentryLevel.Fatal },
            { LogLevel.Info, SentryLevel.Info },
            { LogLevel.Trace, SentryLevel.Debug },
            { LogLevel.Warn, SentryLevel.Warning },
        };

        private static readonly IDictionary<LogLevel, BreadcrumbLevel> BreadcrumbLevelMap = new Dictionary<LogLevel, BreadcrumbLevel>
        {
            { LogLevel.Debug, BreadcrumbLevel.Debug },
            { LogLevel.Error, BreadcrumbLevel.Error },
            { LogLevel.Fatal, BreadcrumbLevel.Error },
            { LogLevel.Info, BreadcrumbLevel.Info },
            { LogLevel.Trace, BreadcrumbLevel.Debug },
            { LogLevel.Warn, BreadcrumbLevel.Warning },
        };

        private readonly DateTime _startTime = DateTime.UtcNow;
        private readonly IDisposable _sdk;
        private readonly SentryDebounce _debounce;

        private bool _disposed;
        private bool _unauthorized;

        public bool FilterEvents { get; set; }
        public bool SentryEnabled { get; set; }

        // Stable, anonymous installation id, persisted in config.xml and pushed in
        // by ReconfigureLogging once the config file has been read. Until then we
        // fall back to the machine-derived token so early-boot events still carry
        // an id. Never log this value and never expose it in the API or the UI.
        public string InstallId
        {
            get => _installId;
            set
            {
                if (value.IsNullOrWhiteSpace() || value == _installId)
                {
                    return;
                }

                _installId = value;
                ApplyInstallId();
            }
        }

        private string _installId;

        private string CurrentInstallId => _installId.IsNullOrWhiteSpace() ? HashUtil.AnonymousToken() : _installId;

        public SentryTarget(string dsn, IAppFolderInfo appFolderInfo)
        {
            _sdk = SentrySdk.Init(o =>
                                  {
                                      o.Dsn = dsn;
                                      o.AttachStacktrace = true;
                                      o.MaxBreadcrumbs = 200;
                                      CaptureOnlyThroughLogger(o);
                                      o.Release = $"{BuildInfo.AppName}@{BuildInfo.Release}";
                                      o.SetBeforeSend(x => SentryCleanser.CleanseEvent(x));
                                      o.SetBeforeBreadcrumb(x => SentryCleanser.CleanseBreadcrumb(x));
                                      o.Environment = BuildInfo.Branch;

                                      // Crash free run statistics (sends a ping for healthy and for crashes sessions)
                                      o.AutoSessionTracking = false;

                                      // Caches files in the event device is offline
                                      // Sentry creates a 'sentry' sub directory, no need to concat here
                                      o.CacheDirectoryPath = appFolderInfo.GetAppDataPath();

                                      // default environment is production
                                      if (!RuntimeInfo.IsProduction)
                                      {
                                          if (RuntimeInfo.IsDevelopment)
                                          {
                                              o.Environment = "development";
                                          }
                                          else if (RuntimeInfo.IsTesting)
                                          {
                                              o.Environment = "testing";
                                          }
                                          else
                                          {
                                              o.Environment = "other";
                                          }
                                      }
                                  });

            InitializeScope();

            _debounce = new SentryDebounce();

            // initialize to true and reconfigure later
            // Otherwise it will default to false and any errors occurring
            // before config file gets read will not be filtered
            FilterEvents = true;
            SentryEnabled = true;
        }

        // The SDK also captures unhandled and unobserved exceptions by itself. Those
        // events never reach Write, so they skip SentryEnabled (the analytics
        // setting), every filter and the debounce. GlobalExceptionHandlers already
        // logs both kinds, so this target sees them without the SDK's help.
        public static void CaptureOnlyThroughLogger(SentryOptions options)
        {
            options.DisableAppDomainUnhandledExceptionCapture();
            options.DisableUnobservedTaskExceptionCapture();
        }

        public void InitializeScope()
        {
            SentrySdk.ConfigureScope(scope =>
            {
                scope.User = new SentryUser
                {
                    Id = CurrentInstallId
                };

                scope.Contexts.App.Name = BuildInfo.AppName;
                scope.Contexts.App.Version = BuildInfo.Version.ToString();
                scope.Contexts.App.StartTime = _startTime;
                scope.Contexts.App.Hash = CurrentInstallId;
                scope.Contexts.App.Build = BuildInfo.Release; // Git commit cache?

                scope.SetTag("culture", Thread.CurrentThread.CurrentCulture.Name);
                scope.SetTag("branch", BuildInfo.Branch);
                scope.SetTag("runtime_identifier", System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier);
            });
        }

        private void ApplyInstallId()
        {
            SentrySdk.ConfigureScope(scope =>
            {
                var id = CurrentInstallId;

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

        public void UpdateScope(IOsInfo osInfo)
        {
            SentrySdk.ConfigureScope(scope =>
            {
                scope.SetTag("is_containerized", $"{osInfo.IsContainerized}");
            });
        }

        public void UpdateScope(Version databaseVersion, int migration, string updateBranch, IPlatformInfo platformInfo)
        {
            SentrySdk.ConfigureScope(scope =>
            {
                scope.Environment = updateBranch;
                scope.SetTag("runtime_version", $"{PlatformInfo.PlatformName} {platformInfo.Version}");

                if (databaseVersion != default(Version))
                {
                    scope.SetTag("sqlite_version", $"{databaseVersion}");
                    scope.SetTag("database_migration", $"{migration}");
                }
            });
        }

        private void OnError(Exception ex)
        {
            var webException = ex as WebException;

            if (webException != null)
            {
                var response = webException.Response as HttpWebResponse;
                var statusCode = response?.StatusCode;
                if (statusCode == HttpStatusCode.Unauthorized)
                {
                    _unauthorized = true;
                    _debounce.Clear();
                }
            }

            InternalLogger.Error(ex, "Unable to send error to Sentry");
        }

        private static List<string> GetFingerPrint(LogEventInfo logEvent)
        {
            if (logEvent.Properties.ContainsKey("Sentry"))
            {
                return ((string[])logEvent.Properties["Sentry"]).ToList();
            }

            var fingerPrint = new List<string>
            {
                logEvent.Level.ToString(),
                logEvent.LoggerName,
                logEvent.Message
            };

            var ex = logEvent.Exception;

            if (ex != null)
            {
                fingerPrint.Add(ex.GetType().FullName);
                if (ex.TargetSite != null)
                {
                    fingerPrint.Add(ex.TargetSite.ToString());
                }

                if (ex.InnerException != null)
                {
                    fingerPrint.Add(ex.InnerException.GetType().FullName);
                }
                else if (IncludeExceptionMessageTypes.Contains(ex.GetType().Name))
                {
                    fingerPrint.Add(ex?.Message);
                }
            }

            return fingerPrint;
        }

        // AssemblyLoader's startup check: the platform assembly (Gamarr.Windows /
        // Gamarr.Mono) is missing because someone built the solution without
        // -p:Platform. The exception message already tells them how to fix it.
        // A "-dev" configuration stamp only comes from a self-built package
        // (release.yml rejects it), so it is their build, not a packaging bug.
        // Official packages still report it, since there it would be ours.
        public static bool IsSelfBuiltMissingAssembly(Exception ex, string branch)
        {
            return ex is MissingPlatformAssemblyException &&
                   branch != null &&
                   branch.EndsWith("-dev", StringComparison.OrdinalIgnoreCase);
        }

        public bool IsSentryMessage(LogEventInfo logEvent)
        {
            if (logEvent.Properties.ContainsKey("Sentry"))
            {
                return logEvent.Properties["Sentry"] != null;
            }

            if (logEvent.Level >= LogLevel.Error && logEvent.Exception != null)
            {
                if (FilterEvents)
                {
                    var exceptions = new List<Exception>();

                    var aggEx = logEvent.Exception as AggregateException;

                    if (aggEx != null && aggEx.InnerExceptions.Count > 0)
                    {
                        exceptions.AddRange(aggEx.InnerExceptions);
                    }
                    else
                    {
                        exceptions.Add(logEvent.Exception);
                    }

                    // If any are sentry then send to sentry
                    foreach (var ex in exceptions)
                    {
                        var isSentry = true;

                        var sqlEx = ex as SQLiteException;
                        if (sqlEx != null && FilteredSQLiteErrors.Contains(sqlEx.ResultCode))
                        {
                            isSentry = false;
                        }

                        var pgEx = ex as PostgresException;
                        if (pgEx != null && FilteredPostgresErrorCodes.Contains(pgEx.SqlState))
                        {
                            isSentry = false;
                        }

                        // We don't care about transient network and timeout errors
                        var npgEx = ex as NpgsqlException;
                        if (npgEx != null && npgEx.IsTransient)
                        {
                            isSentry = false;
                        }

                        // Check the whole inner exception chain so filtered exceptions
                        // wrapped by e.g. ReleaseDownloadException are still filtered
                        var wrappedByDownloadClient = false;

                        for (var inner = ex; inner != null; inner = inner.InnerException)
                        {
                            if (inner.GetType().Name == "DownloadClientException")
                            {
                                wrappedByDownloadClient = true;
                            }

                            // A 4xx (404 wrong URL Base, 400, 405...) from the user's own download
                            // client is a misconfigured host/port/URL Base, not a Gamarr bug.
                            if (wrappedByDownloadClient &&
                                inner is HttpException clientHttpEx &&
                                clientHttpEx.Response != null &&
                                (int)clientHttpEx.Response.StatusCode >= 400 &&
                                (int)clientHttpEx.Response.StatusCode < 500)
                            {
                                isSentry = false;
                                break;
                            }

                            if (IsFilteredByType(inner) ||
                                FilteredExceptionTypeNames.Contains(inner.GetType().Name))
                            {
                                isSentry = false;
                                break;
                            }

                            if (IsSelfBuiltMissingAssembly(inner, BuildInfo.Branch))
                            {
                                isSentry = false;
                                break;
                            }

                            if (FilteredExceptionMessages.Any(x => inner.Message.Contains(x)))
                            {
                                isSentry = false;
                                break;
                            }

                            if (inner is HttpException httpEx &&
                                httpEx.Response != null &&
                                IsFilteredHttpStatusCode(httpEx.Response.StatusCode))
                            {
                                isSentry = false;
                                break;
                            }
                        }

                        if (isSentry)
                        {
                            return true;
                        }
                    }

                    // The exception or aggregate exception children were not sentry exceptions
                    return false;
                }

                return true;
            }

            return false;
        }

        protected override void Write(LogEventInfo logEvent)
        {
            if (_unauthorized || !SentryEnabled)
            {
                return;
            }

            try
            {
                SentrySdk.AddBreadcrumb(logEvent.FormattedMessage, logEvent.LoggerName, level: BreadcrumbLevelMap[logEvent.Level]);

                // don't report non-critical events without exceptions
                if (!IsSentryMessage(logEvent))
                {
                    return;
                }

                var fingerPrint = GetFingerPrint(logEvent);
                if (!_debounce.Allowed(fingerPrint))
                {
                    return;
                }

                var extras = logEvent.Properties.ToDictionary(x => x.Key.ToString(), x => (object)x.Value.ToString());
                extras.Remove("Sentry");

                if (logEvent.Exception != null)
                {
                    foreach (DictionaryEntry data in logEvent.Exception.Data)
                    {
                        extras.Add(data.Key.ToString(), data.Value.ToString());
                    }
                }

                var level = LoggingLevelMap[logEvent.Level];
                var sentryEvent = new SentryEvent(logEvent.Exception)
                {
                    Level = level,
                    Logger = logEvent.LoggerName,
                    Message = logEvent.FormattedMessage
                };

                if (level is SentryLevel.Fatal && logEvent.Exception is not null)
                {
                    // Usages of 'fatal' here indicates the process will crash. In Sentry this is represented with
                    // the 'unhandled' exception flag
                    logEvent.Exception.SetSentryMechanism("Logger.Fatal", "Logger.Fatal was called", false);
                }

                sentryEvent.SetExtras(extras);
                sentryEvent.SetFingerprint(fingerPrint);

                SentrySdk.CaptureEvent(sentryEvent);
            }
            catch (Exception e)
            {
                OnError(e);
            }
        }

        // https://stackoverflow.com/questions/2496311/implementing-idisposable-on-a-subclass-when-the-parent-also-implements-idisposab
        protected override void Dispose(bool disposing)
        {
            // Only do something if we're not already disposed
            if (_disposed)
            {
                // If disposing == true, we're being called from a call to base.Dispose().  In this case, we Dispose() our logger
                // If we're being called from a finalizer, our logger will get finalized as well, so no need to do anything.
                if (disposing)
                {
                    _sdk?.Dispose();
                }

                // Flag us as disposed.  This allows us to handle multiple calls to Dispose() as well as ObjectDisposedException
                _disposed = true;
            }

            // This should always be safe to call multiple times!
            // We could include it in the check for disposed above, but I left it out to demonstrate that it's safe
            base.Dispose(disposing);
        }
    }
}
