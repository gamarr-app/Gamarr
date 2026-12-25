import { act, render } from '@testing-library/react';
import { Provider } from 'react-redux';
import { applyMiddleware, combineReducers, createStore } from 'redux';
import { enableBatching } from 'redux-batched-actions';
import { thunk } from 'redux-thunk';
import { reducers, setAddGameDefault } from 'Store/Actions/addGameActions';
import { update } from 'Store/Actions/baseActions';
import createHandleActions from 'Store/Actions/Creators/createHandleActions';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import AddNewGameModalContentConnector from './AddNewGameModalContentConnector';

import '@testing-library/jest-dom';

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

jest.mock('Utilities/createAjaxRequest', () => ({
  __esModule: true,
  default: jest.fn(),
}));

jest.mock('Store/Actions/settingsActions', () => ({
  fetchPlatformRootFolders: () => ({ type: 'test/fetchPlatformRootFolders' }),
}));

interface ContentProps {
  platform?: { value: string };
  rootFolderPath?: { value: string };
  platformOptions?: { key: string }[];
  onInputChange: (change: { name: string; value: unknown }) => void;
  onAddGamePress: () => void;
}

// The dialog's own form is covered by AddNewGameModalContent.test.tsx; what is
// under test here is what the connector hands it and does with what it gets
// back.
let mockContentProps: ContentProps | undefined = undefined;

jest.mock('./AddNewGameModalContent', () => ({
  __esModule: true,
  default: (props: ContentProps) => {
    mockContentProps = props;

    return <div />;
  },
}));

const platformRootFolders = [
  { id: 1, platform: 'pc', path: '/games/PC' },
  { id: 2, platform: 'nintendoSwitch2', path: '/roms/switch-2/roms' },
];

// What IGDB lists Stardew Valley on, PC first as it usually is
const platforms = [
  { name: 'PC (Microsoft Windows)', family: 'pc' },
  { name: 'Nintendo Switch', family: 'nintendoSwitch' },
  { name: 'Xbox One', family: 'xbox' },
];

const searchResult = {
  id: 17000,
  internalId: 0,
  igdbId: 17000,
  steamAppId: 0,
  rawgId: 0,
  title: 'Stardew Valley',
  platforms,
};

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

function createTestStore(
  library: LibraryGame[] = [],
  rootFolders = platformRootFolders
) {
  const store = createStore(
    // The app's root reducer unpacks batched actions, so must this one
    enableBatching(
      combineReducers({
        addGame: reducers,
        games: createHandleActions({}, { items: library }, 'games'),
        gameCollections: () => ({ items: [] }),
        settings: () => ({
          platformRootFolders: {
            isPopulated: true,
            items: rootFolders,
          },
        }),
        app: () => ({ dimensions: { isSmallScreen: false } }),
        system: () => ({ status: { item: { isWindows: false } } }),
      }) as never
    ) as never,
    applyMiddleware(thunk as never)
  );

  store.dispatch(update({ section: 'addGame', data: [searchResult] }) as never);

  return store;
}

type TestStore = ReturnType<typeof createTestStore>;

function getDefaults(store: TestStore) {
  return (
    store.getState() as unknown as {
      addGame: { defaults: { platform: string; rootFolderPath: string } };
    }
  ).addGame.defaults;
}

function givenDefaults(
  store: TestStore,
  defaults: { platform?: string; rootFolderPath?: string }
) {
  act(() => {
    store.dispatch(setAddGameDefault(defaults) as never);
  });
}

function renderConnector(store: TestStore) {
  const onModalClose = jest.fn();

  render(
    <Provider store={store as never}>
      <AddNewGameModalContentConnector
        igdbId={17000}
        steamAppId={0}
        rawgId={0}
        title="Stardew Valley"
        year={2016}
        folder="Stardew Valley (2016)"
        images={[]}
        platforms={platforms}
        onModalClose={onModalClose}
      />
    </Provider>
  );

  return onModalClose;
}

function content(): ContentProps {
  if (!mockContentProps) {
    throw new Error('The dialog was never rendered');
  }

  return mockContentProps;
}

function change(name: string, value: unknown) {
  act(() => {
    content().onInputChange({ name, value });
  });
}

function pressAdd() {
  act(() => {
    content().onAddGamePress();
  });
}

function lastRequestBody() {
  const calls = jest.mocked(createAjaxRequest).mock.calls;
  const options = calls[calls.length - 1]?.[0] as { data: string };

  return JSON.parse(options.data) as {
    platform: string;
    rootFolderPath: string;
  };
}

describe('AddNewGameModalContentConnector', () => {
  let requests: Handlers[] = [];

  beforeEach(() => {
    mockContentProps = undefined;
    jest.mocked(createAjaxRequest).mockReset();
    requests = givenRequests();
  });

  describe('after an add', () => {
    // The add put the title in the library for the platform just added, which
    // used to move the dialog's selection onto the first platform left (PC),
    // and that is what the next add opened on and the root folder it filled in.
    it('should remember the platform that was added for the next one', () => {
      const store = createTestStore();
      const onModalClose = renderConnector(store);

      change('platform', 'nintendoSwitch2');

      expect(getDefaults(store).rootFolderPath).toBe('/roms/switch-2/roms');

      pressAdd();

      expect(lastRequestBody().platform).toBe('nintendoSwitch2');

      act(() => {
        requests[0]?.done?.({
          id: 494,
          igdbId: 17000,
          steamAppId: 0,
          rawgId: 0,
          platform: 'nintendoSwitch2',
          titleSlug: '17000-nintendoswitch2',
        });
      });

      expect(onModalClose).toHaveBeenCalledTimes(1);
      expect(getDefaults(store).platform).toBe('nintendoSwitch2');
      expect(getDefaults(store).rootFolderPath).toBe('/roms/switch-2/roms');
    });
  });

  describe('for a title partly in the library', () => {
    const pcOnly: LibraryGame[] = [
      { id: 1, igdbId: 17000, steamAppId: 0, rawgId: 0, platform: 'pc' },
    ];

    it('should open on a platform it is not in the library for', () => {
      const store = createTestStore(pcOnly);

      renderConnector(store);

      expect(getDefaults(store).platform).toBe('nintendoSwitch');
      expect(content().platformOptions?.map((o) => o.key)).not.toContain('pc');
    });

    it('should not follow a root folder onto a platform it is already added for', () => {
      const store = createTestStore([
        ...pcOnly,
        {
          id: 2,
          igdbId: 17000,
          steamAppId: 0,
          rawgId: 0,
          platform: 'nintendoSwitch2',
        },
      ]);
      givenDefaults(store, { rootFolderPath: '/games/PC' });

      renderConnector(store);

      expect(getDefaults(store).platform).toBe('nintendoSwitch');

      change('rootFolderPath', '/roms/switch-2/roms');

      expect(getDefaults(store).platform).toBe('nintendoSwitch');
      expect(getDefaults(store).rootFolderPath).toBe('/roms/switch-2/roms');
    });
  });

  // The user who picks the Switch 2 folder means Switch 2. An explicit platform
  // outranks the one a folder implies (here and in AddGameService), so a dialog
  // left on PC stored a PC entry in the Switch 2 folder (#311).
  describe('when the root folder is picked', () => {
    it('should select the platform the folder is mapped to', () => {
      const store = createTestStore();
      givenDefaults(store, { platform: 'pc', rootFolderPath: '/games/PC' });
      renderConnector(store);

      change('rootFolderPath', '/roms/switch-2/roms');

      expect(content().platform?.value).toBe('nintendoSwitch2');
      expect(content().rootFolderPath?.value).toBe('/roms/switch-2/roms');

      pressAdd();

      expect(lastRequestBody()).toMatchObject({
        platform: 'nintendoSwitch2',
        rootFolderPath: '/roms/switch-2/roms',
      });
    });

    it('should select the platform for a folder inside the mapped one', () => {
      const store = createTestStore();
      givenDefaults(store, { platform: 'pc', rootFolderPath: '/games/PC' });
      renderConnector(store);

      change('rootFolderPath', '/roms/switch-2/roms/Indie');

      expect(getDefaults(store).platform).toBe('nintendoSwitch2');
      expect(getDefaults(store).rootFolderPath).toBe(
        '/roms/switch-2/roms/Indie'
      );
    });

    it('should leave the platform alone for a folder with no mapping', () => {
      const store = createTestStore();
      givenDefaults(store, { platform: 'pc', rootFolderPath: '/games/PC' });
      renderConnector(store);

      change('rootFolderPath', '/media/other');

      expect(getDefaults(store).platform).toBe('pc');
      expect(getDefaults(store).rootFolderPath).toBe('/media/other');
    });

    // RootFolderSelectInput fills an empty folder in with its first one
    // without the user having picked anything. The folder is only still empty
    // here for a platform with no mapped folder of its own.
    it('should leave the platform alone when the folder was only filled in', () => {
      const store = createTestStore();
      givenDefaults(store, { platform: 'xbox', rootFolderPath: '' });
      renderConnector(store);

      expect(getDefaults(store).rootFolderPath).toBe('');

      change('rootFolderPath', '/roms/switch-2/roms');

      expect(getDefaults(store).platform).toBe('xbox');
      expect(getDefaults(store).rootFolderPath).toBe('/roms/switch-2/roms');
    });
  });

  describe('with a generic PlayStation root folder', () => {
    const rootFolders = [
      ...platformRootFolders,
      { id: 3, platform: 'playStation', path: '/roms/playstation' },
    ];

    it('should use it for a PS5 add and keep PS5 when it is picked', () => {
      const store = createTestStore([], rootFolders);
      givenDefaults(store, { platform: 'pc', rootFolderPath: '/games/PC' });
      renderConnector(store);

      change('platform', 'sonyPS5');

      expect(getDefaults(store).rootFolderPath).toBe('/roms/playstation');

      change('rootFolderPath', '/roms/playstation');

      expect(getDefaults(store).platform).toBe('sonyPS5');
    });
  });
});
