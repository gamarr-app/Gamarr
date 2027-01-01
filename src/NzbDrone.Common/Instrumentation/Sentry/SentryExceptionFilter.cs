using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using DryIoc;
using NzbDrone.Common.Composition;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Exceptions;
using NzbDrone.Common.Http;
using Sentry;

namespace NzbDrone.Common.Instrumentation.Sentry
{
    // Which exceptions are the user's machine, network or configuration rather
    // than a Gamarr fault. SentryTarget keeps the lists it shares with Radarr;
    // everything Gamarr added is here.
    public static class SentryExceptionFilter
    {
        // Text matching is the last resort, only for third-party or cross-assembly
        // failures that expose no typed handle. Each entry says why.
        public static readonly List<string> FilteredExceptionMessages = new List<string>
        {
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

        // Exceptions defined in assemblies Common cannot reference (Core, Host,
        // and Kestrel, which Common has no dependency on), so the only handle is
        // the type name. Everything Common can reference is matched by real type in
        // IsFilteredByType instead.
        private static readonly HashSet<string> FilteredExceptionTypeNames = new HashSet<string>
        {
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

        private static readonly Regex Http5xxFailure =
            new (@"HTTP request failed:\s*\[5\d\d:", RegexOptions.Compiled);

        private static readonly ISharedFramework RunningFramework = new SharedFramework();

        private static readonly string[] ExternalMetadataLoggers =
        {
            "RawgProxy",
            "IgdbProxy",
            "SteamStoreProxy",
            "TwitchProxy",
        };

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

        // Walks the whole inner exception chain, so a filtered exception wrapped by
        // e.g. ReleaseDownloadException is still filtered. typeNames and messages
        // are SentryTarget's own lists, checked alongside ours.
        public static bool IsFiltered(Exception exception, ICollection<string> typeNames, IReadOnlyCollection<string> messages)
        {
            var wrappedByDownloadClient = false;

            for (var inner = exception; inner != null; inner = inner.InnerException)
            {
                var typeName = inner.GetType().Name;

                if (typeName == "DownloadClientException")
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
                    return true;
                }

                if (IsFilteredByType(inner) ||
                    typeNames.Contains(typeName) ||
                    FilteredExceptionTypeNames.Contains(typeName))
                {
                    return true;
                }

                if (IsSelfBuiltMissingAssembly(inner, BuildInfo.Branch))
                {
                    return true;
                }

                if (IsFromRemovedFramework(inner, RunningFramework))
                {
                    return true;
                }

                if (messages.Concat(FilteredExceptionMessages).Any(x => inner.Message.Contains(x)))
                {
                    return true;
                }

                if (inner is HttpException httpEx &&
                    httpEx.Response != null &&
                    IsFilteredHttpStatusCode(httpEx.Response.StatusCode))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsFilteredEvent(SentryEvent sentryEvent)
        {
            // 5xx responses from third-party metadata APIs (Steam, IGDB, RAWG,
            // Twitch) are operational noise, not bugs in Gamarr. They're already
            // handled by the calling code (search just degrades to other
            // sources) — there's no action a maintainer can take.
            if (sentryEvent.SentryExceptions is null)
            {
                return false;
            }

            var logger = sentryEvent.Logger ?? string.Empty;
            if (!ExternalMetadataLoggers.Any(l => logger.EndsWith(l, StringComparison.Ordinal)))
            {
                return false;
            }

            return sentryEvent.SentryExceptions.Any(ex =>
                (ex.Type ?? string.Empty).EndsWith("HttpException", StringComparison.Ordinal) &&
                Http5xxFailure.IsMatch(ex.Value ?? string.Empty));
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

        // .NET was upgraded under the running process, so assemblies it hadn't
        // loaded yet are gone until a restart; SharedFrameworkRemovedCheck tells
        // the user. With the folders still there, a missing assembly is our
        // packaging bug and still reports. A failed load names the assembly in
        // full, unlike a missing data file.
        public static bool IsFromRemovedFramework(Exception ex, ISharedFramework sharedFramework)
        {
            return ex is FileNotFoundException fileEx &&
                   fileEx.FileName != null &&
                   fileEx.FileName.Contains(", PublicKeyToken=", StringComparison.Ordinal) &&
                   sharedFramework.IsRemoved();
        }
    }
}
