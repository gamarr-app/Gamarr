import * as sentry from '@sentry/browser';
import { cleanseData, createMiddleware } from './createSentryMiddleware';

// A spy on the namespace import would only patch this file's copy of it.
jest.mock('@sentry/browser', () => ({
  ...jest.requireActual('@sentry/browser'),
  captureException: jest.fn(),
}));

function eventFor(message: string) {
  const event = { exception: { values: [{ value: message }] } };

  return cleanseData(
    event as sentry.ErrorEvent,
    {
      originalException: new Error(message),
    } as sentry.EventHint
  );
}

describe('cleanseData', () => {
  it.each([
    'Server returned handshake error: Handshake was canceled.',
    "Failed to start the transport 'WebSockets': Error: WebSocket failed to connect.",
    'The connection was stopped during negotiation.',
    'The underlying connection was closed before the hub handshake could complete.',
    'Unable to connect to the server with any of the available transports.',
    'Server timeout elapsed without receiving a message from the server.',
  ])('drops the SignalR connection error %p', (message) => {
    expect(eventFor(message)).toBeNull();
  });

  it('drops innocuous browser errors', () => {
    expect(eventFor('ResizeObserver loop limit exceeded')).toBeNull();
  });

  it('keeps errors from our own code', () => {
    expect(
      eventFor("Cannot destructure property 'title' of 'r' as it is undefined.")
    ).not.toBeNull();
  });

  function eventThrownFrom(filenames: string[]) {
    const event = {
      exception: {
        values: [
          {
            value: 'Failed to connect to MetaMask',
            stacktrace: {
              frames: filenames.map((filename) => ({ filename })),
            },
          },
        ],
      },
    };

    return cleanseData(event as sentry.ErrorEvent, {} as sentry.EventHint);
  }

  it('drops errors thrown by a browser extension script', () => {
    expect(
      eventThrownFrom([
        'chrome-extension://nkbihfbeogaeaoehlefnkodbefgpgknn/scripts/inpage.js',
      ])
    ).toBeNull();
  });

  it('keeps our errors when an extension only wrapped our code', () => {
    expect(
      eventThrownFrom([
        'moz-extension://abc/content.js',
        'http://localhost:6767/frontend_src_bootstrap_tsx.js',
      ])
    ).not.toBeNull();
  });
});

describe('createMiddleware', () => {
  it('sends only the action type when dispatch throws', () => {
    const capture = jest.mocked(sentry.captureException);

    jest.spyOn(console, 'error').mockImplementation(() => undefined);

    const store = { getState: () => ({ settings: { apiKey: 'SECRET-KEY' } }) };
    const next = () => {
      throw new Error('boom');
    };
    const action = { type: 'doThing', payload: { password: 'SECRET-PW' } };

    createMiddleware()(store as never)(next)(action);

    expect(capture).toHaveBeenCalledTimes(1);

    const context = capture.mock.calls[0][1];

    expect(context).toEqual({ extra: { action: 'doThing' } });
    expect(JSON.stringify(context)).not.toContain('SECRET');
  });
});
