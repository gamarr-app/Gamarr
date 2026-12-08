import { applyMiddleware, combineReducers, createStore } from 'redux';
import { enableBatching } from 'redux-batched-actions';
import { thunk } from 'redux-thunk';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import { addGame, lookupGame, reducers } from './addGameActions';

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

jest.mock('Utilities/createAjaxRequest', () => ({
  __esModule: true,
  default: jest.fn(),
}));

interface Handlers {
  done?: (data: unknown) => void;
  fail?: (xhr: unknown) => void;
}

// A request that settles when the test says so
function givenRequests() {
  const requests: Handlers[] = [];

  jest.mocked(createAjaxRequest).mockImplementation((() => {
    const handlers: Handlers = {};
    requests.push(handlers);

    const request = {
      done: (callback: (data: unknown) => void) => {
        handlers.done = callback;
        return request;
      },
      fail: (callback: (xhr: unknown) => void) => {
        handlers.fail = callback;
        return request;
      },
    };

    return { request, abortRequest: jest.fn() };
  }) as never);

  return requests;
}

interface LibraryGame {
  id: number;
  igdbId: number;
  steamAppId: number;
  rawgId: number;
  platform: string;
}

function createTestStore(library: LibraryGame[] = []) {
  return createStore(
    // The app's root reducer unpacks batched actions, so must this one
    enableBatching(
      combineReducers({
        addGame: reducers,
        games: () => ({ items: library }),
        gameCollections: () => ({ items: [] }),
      }) as never
    ) as never,
    applyMiddleware(thunk as never)
  );
}

type TestStore = ReturnType<typeof createTestStore>;

interface AddGameTestState {
  addGame: {
    isAdding: boolean;
    isAdded: boolean;
    addError: { message?: string } | null;
    items: {
      id: number;
      internalId: number;
      title: string;
      rawgId?: number;
      steamAppId?: number;
    }[];
  };
}

function getAddGame(store: TestStore) {
  return (store.getState() as unknown as AddGameTestState).addGame;
}

const addOptions = {
  rootFolderPath: '/games',
  monitor: 'gameOnly' as const,
  qualityProfileId: 1,
  minimumAvailability: 'released' as const,
  tags: [],
};

// Rollcage (1999) is on RAWG only: no Steam page, and no IGDB id because IGDB
// isn't configured. Every row below has igdbId 0 and steamAppId 0.
const rollcage = {
  id: 0,
  igdbId: 0,
  steamAppId: 0,
  rawgId: 777,
  title: 'Rollcage',
  year: 1999,
};

const otherRawgGame = {
  id: 0,
  igdbId: 0,
  steamAppId: 0,
  rawgId: 778,
  title: 'Rollcage Stage II',
  year: 2000,
};

function lookUp(store: TestStore, requests: Handlers[], results: object[]) {
  store.dispatch(lookupGame({ term: 'rollcage' }) as never);
  requests[requests.length - 1]?.done?.(results);
}

describe('addGame actions', () => {
  let requests: Handlers[] = [];

  beforeEach(() => {
    jest.mocked(createAjaxRequest).mockReset();
    requests = givenRequests();
  });

  describe('lookup', () => {
    it('should give results without an igdb or steam id their own row', () => {
      const store = createTestStore();

      lookUp(store, requests, [rollcage, otherRawgGame]);

      const { items } = getAddGame(store);

      expect(items).toHaveLength(2);
      expect(new Set(items.map((i) => i.id)).size).toBe(2);
    });
  });

  describe('adding a game found only on RAWG', () => {
    it('should send the add request for the pressed result', () => {
      const store = createTestStore();

      lookUp(store, requests, [rollcage, otherRawgGame]);

      store.dispatch(
        addGame({
          igdbId: 0,
          steamAppId: 0,
          rawgId: 778,
          ...addOptions,
        }) as never
      );

      const call = jest.mocked(createAjaxRequest).mock.calls[1]?.[0];

      expect(call).toMatchObject({ url: '/game', method: 'POST' });

      const body = JSON.parse(call?.data as string);

      expect(body.rawgId).toBe(778);
      expect(body.title).toBe('Rollcage Stage II');
      expect(body.id).toBe(0);
      expect(getAddGame(store).isAdding).toBe(true);
    });

    it('should mark only the added result as added', () => {
      const store = createTestStore();

      lookUp(store, requests, [rollcage, otherRawgGame]);

      store.dispatch(
        addGame({
          igdbId: 0,
          steamAppId: 0,
          rawgId: 778,
          ...addOptions,
        }) as never
      );

      requests[1]?.done?.({ ...otherRawgGame, id: 55 });

      const state = getAddGame(store);

      expect(state.isAdded).toBe(true);
      expect(state.addError).toBeNull();
      expect(state.items.find((i) => i.rawgId === 778)?.internalId).toBe(55);
      expect(state.items.find((i) => i.rawgId === 777)?.internalId).toBe(0);
    });

    it('should still add the title for another platform when it is already in the library', () => {
      const store = createTestStore([
        { id: 5, igdbId: 0, steamAppId: 0, rawgId: 777, platform: 'pc' },
      ]);

      lookUp(store, requests, [rollcage]);

      store.dispatch(
        addGame({
          igdbId: 0,
          steamAppId: 0,
          rawgId: 777,
          platform: 'playStation',
          ...addOptions,
        }) as never
      );

      const call = jest.mocked(createAjaxRequest).mock.calls[1]?.[0];
      const body = JSON.parse(call?.data as string);

      expect(body.platform).toBe('playStation');
      expect(body.rawgId).toBe(777);
    });
  });

  describe('when the game cannot be added', () => {
    it('should report that the result was not found instead of doing nothing', () => {
      const store = createTestStore();

      lookUp(store, requests, [rollcage]);

      store.dispatch(
        addGame({
          igdbId: 0,
          steamAppId: 0,
          rawgId: 999,
          ...addOptions,
        }) as never
      );

      const state = getAddGame(store);

      // Only the lookup went out
      expect(createAjaxRequest).toHaveBeenCalledTimes(1);
      expect(state.isAdding).toBe(false);
      expect(state.addError?.message).toBe('AddGameNotFound');
    });

    it('should report a game with no id instead of doing nothing', () => {
      const store = createTestStore();

      lookUp(store, requests, [{ ...rollcage, rawgId: 0 }]);

      store.dispatch(
        addGame({
          igdbId: 0,
          steamAppId: 0,
          rawgId: 0,
          ...addOptions,
        }) as never
      );

      const state = getAddGame(store);

      expect(createAjaxRequest).toHaveBeenCalledTimes(1);
      expect(state.isAdding).toBe(false);
      expect(state.addError?.message).toBe('AddGameNoId');
    });

    it('should keep the server error when the add is rejected', () => {
      const store = createTestStore();

      lookUp(store, requests, [rollcage]);

      store.dispatch(
        addGame({
          igdbId: 0,
          steamAppId: 0,
          rawgId: 777,
          ...addOptions,
        }) as never
      );

      requests[1]?.fail?.({ status: 400, responseJSON: [] });

      const state = getAddGame(store);

      expect(state.isAdding).toBe(false);
      expect(state.isAdded).toBe(false);
      expect(state.addError).toMatchObject({ status: 400 });
    });

    it('should forget the error of an earlier add when pressing Add again', () => {
      const store = createTestStore();

      lookUp(store, requests, [rollcage]);

      store.dispatch(
        addGame({ igdbId: 0, rawgId: 999, ...addOptions }) as never
      );

      expect(getAddGame(store).addError).not.toBeNull();

      store.dispatch(
        addGame({ igdbId: 0, rawgId: 777, ...addOptions }) as never
      );

      expect(getAddGame(store).addError).toBeNull();
    });
  });
});
