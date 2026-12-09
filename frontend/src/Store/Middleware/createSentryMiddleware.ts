import * as sentry from '@sentry/browser';
import _ from 'lodash';
import { Middleware } from 'redux';
import parseUrl from 'Utilities/String/parseUrl';

interface StackFrame {
  filename?: string;
}

const IgnoreErrors: RegExp[] = [
  // Innocuous browser errors
  /ResizeObserver loop limit exceeded/,
  /ResizeObserver loop completed with undelivered notifications/,

  // SignalR connection churn. Losing the hub is a state this app models and
  // shows the user (automatic reconnect, then ConnectionLostModal), not a
  // crash — it usually means a restarted server or a reverse proxy that won't
  // carry WebSockets/SSE. These only reach Sentry because @microsoft/signalr
  // rejects internal promises nobody is awaiting, so they arrive as
  // unhandledrejection and look like faults in our code.
  /Server returned handshake error/,
  /Failed to start the transport/,
  /(WebSocket|EventSource) failed to connect/,
  /before the hub handshake could complete/,
  /The connection was stopped during negotiation/,
  /Unable to connect to the server with any of the available transports/,
  /Server timeout elapsed without receiving a message from the server/,
];

// Browser extensions (wallets, ad blockers, password managers) inject scripts
// into every page they run on, and their errors surface through our
// window.onerror/unhandledrejection hooks. An error thrown by an extension's
// own script is not a fault in Gamarr and nothing here can fix it. Judge by
// the frame that threw (the last one): an extension frame further down the
// stack only means it wrapped one of our functions, and our error must stay.
const ExtensionUrl =
  /^(chrome|moz|safari|safari-web|ms-browser)-extension:\/\//;

function isThrownByBrowserExtension(event: sentry.ErrorEvent): boolean {
  return (event.exception?.values ?? []).some((exception) => {
    const frames = exception.stacktrace?.frames;
    const thrower = frames?.[frames.length - 1];

    return !!thrower?.filename && ExtensionUrl.test(thrower.filename);
  });
}

function cleanseUrl(url: string): string {
  const properties = parseUrl(url);

  return `${properties.pathname}${properties.search}`;
}

function shouldIgnoreException(s: string): RegExp | undefined {
  return s ? IgnoreErrors.find((pattern) => pattern.test(s)) : undefined;
}

export function cleanseData(
  event: sentry.ErrorEvent,
  hint: sentry.EventHint
): sentry.ErrorEvent | null {
  // Must run before the frames are cleansed: cleanseUrl drops the scheme.
  if (isThrownByBrowserExtension(event)) {
    return null;
  }

  const result = _.cloneDeep(event);

  const error = hint?.originalException as Error | undefined;

  if (result.transaction) {
    result.transaction = cleanseUrl(result.transaction);
  }

  if (result.exception?.values) {
    result.exception.values.forEach((exception) => {
      const stacktrace = exception.stacktrace;

      if (stacktrace?.frames) {
        stacktrace.frames.forEach((frame) => {
          if (frame.filename) {
            frame.filename = cleanseUrl(frame.filename);
          }
        });
      }
    });
  }

  if (error && error.message && shouldIgnoreException(error.message)) {
    return null;
  }

  if (result.request?.url) {
    result.request.url = cleanseUrl(result.request.url);
  }

  return result;
}

function stripUrlBase(frame: StackFrame): StackFrame {
  if (frame.filename && window.Gamarr.urlBase) {
    frame.filename = frame.filename.replace(window.Gamarr.urlBase, '');
  }
  return frame;
}

export function createMiddleware(): Middleware {
  return () => (next) => (action: unknown) => {
    const actionType =
      typeof action === 'object' && action !== null && 'type' in action
        ? String((action as { type: unknown }).type)
        : 'unknown';

    try {
      // Adds a breadcrumb for reporting later (if necessary).
      sentry.addBreadcrumb({
        category: 'redux',
        message: actionType,
      });

      return next(action);
    } catch (err) {
      if (
        typeof console !== 'undefined' &&
        typeof console.error === 'function'
      ) {
        console.error(`[sentry] Reporting error to Sentry: ${err}`);
      }

      // Send the report including breadcrumbs. Only the action type goes
      // out: the state holds settings and the API key, and an action payload
      // can hold anything the user typed.
      sentry.captureException(err, { extra: { action: actionType } });

      return undefined;
    }
  };
}

export default function createSentryMiddleware(): Middleware | undefined {
  const { analytics, branch, version, release, userHash, isProduction } =
    window.Gamarr;

  if (!analytics) {
    return;
  }

  const dsn =
    'https://1d7f62665cd76786a7b20ff57c609719@o4511054324629504.ingest.us.sentry.io/4511054337081344';

  sentry.init({
    dsn,
    environment: branch,
    release,
    // Sentry 11 sends request and response bodies unless told not to.
    dataCollection: { httpBodies: [] },
    beforeSend: cleanseData,
    integrations: [
      sentry.rewriteFramesIntegration({ iteratee: stripUrlBase }),
      sentry.dedupeIntegration(),
    ],
  });

  sentry.setUser({ username: userHash });
  sentry.setTag('version', version);
  sentry.setTag('production', isProduction);

  return createMiddleware();
}
