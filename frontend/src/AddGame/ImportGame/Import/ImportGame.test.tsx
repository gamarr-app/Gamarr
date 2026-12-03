import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { applyMiddleware, combineReducers, createStore } from 'redux';
import { thunk } from 'redux-thunk';
import {
  clearImportGame,
  importGame,
  queueLookupGame,
  reducers,
  setImportGameValue,
} from 'Store/Actions/importGameActions';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import ImportGame from './ImportGame';

import '@testing-library/jest-dom';

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

// Requests never settle, so the tests only see what would be sent.
jest.mock('Utilities/createAjaxRequest', () => ({
  __esModule: true,
  default: jest.fn(() => ({
    request: { done: jest.fn(), fail: jest.fn(), always: jest.fn() },
    abortRequest: jest.fn(),
  })),
}));

jest.mock('Store/Actions/rootFolderActions', () => ({
  fetchRootFolders: jest.fn(),
}));

jest.mock('Components/Alert', () => ({
  __esModule: true,
  default: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
}));

jest.mock('Components/Loading/LoadingIndicator', () => ({
  __esModule: true,
  default: () => <div />,
}));

jest.mock('Components/Page/PageContent', () => ({
  __esModule: true,
  default: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
}));

jest.mock('Components/Page/PageContentBody', () => ({
  __esModule: true,
  default: ({
    ref,
    children,
  }: {
    ref: React.Ref<HTMLDivElement>;
    children: React.ReactNode;
  }) => <div ref={ref}>{children}</div>,
}));

// The real table is virtualized and renders no rows without a layout.
jest.mock('./ImportGameTableConnector', () => ({
  __esModule: true,
  default: ({
    unmappedFolders,
    selectedState,
    onSelectedChange,
  }: {
    unmappedFolders: { path: string }[];
    selectedState: Record<string, boolean>;
    onSelectedChange: (change: {
      id: string;
      value: boolean;
      shiftKey: boolean;
    }) => void;
  }) => (
    <div>
      {unmappedFolders.map(({ path }) => (
        <input
          key={path}
          type="checkbox"
          aria-label={path}
          checked={!!selectedState[path]}
          onChange={(event) =>
            onSelectedChange({
              id: path,
              value: event.target.checked,
              shiftKey: false,
            })
          }
        />
      ))}
    </div>
  ),
}));

jest.mock('./ImportGameFooterConnector', () => ({
  __esModule: true,
  default: ({ onImportPress }: { onImportPress: () => void }) => (
    <button onClick={onImportPress}>Import</button>
  ),
}));

const platformRootFolders = [
  { platform: 'pc', path: '/games/PC' },
  { platform: 'nintendoSwitch', path: '/games/Switch' },
];

interface Folder {
  path: string;
  steamAppId: number;
}

const getName = (path: string) => path.split('/').pop() ?? '';

function createTestStore() {
  return createStore(
    combineReducers({
      importGame: reducers,
      settings: () => ({ platformRootFolders: { items: platformRootFolders } }),
    }) as never,
    applyMiddleware(thunk as never)
  );
}

type TestStore = ReturnType<typeof createTestStore>;

function getItems(store: TestStore) {
  return (
    store.getState() as unknown as {
      importGame: { items: { id: string; path: string }[] };
    }
  ).importGame.items;
}

function loadFolders(store: TestStore, folders: Folder[]) {
  folders.forEach(({ path, steamAppId }) => {
    // Too short a term to start a lookup; the match is set directly below.
    store.dispatch(
      queueLookupGame({
        id: path,
        path,
        relativePath: path,
        term: '',
      }) as never
    );
    store.dispatch(
      setImportGameValue({
        id: path,
        monitor: 'gameOnly',
        // Steam lookup results always carry igdbId 0
        selectedGame: { steamAppId, igdbId: 0, title: getName(path) },
      })
    );
  });
}

function importAll(folders: Folder[]) {
  const store = createTestStore();
  loadFolders(store, folders);

  const page = (
    <ImportGame
      rootFolderId={1}
      rootFoldersFetching={false}
      rootFoldersPopulated={true}
      unmappedFolders={folders.map(({ path }) => ({
        name: getName(path),
        path,
        relativePath: path,
      }))}
      items={getItems(store)}
      onInputChange={jest.fn()}
      onImportPress={(ids) => store.dispatch(importGame({ ids }) as never)}
    />
  );

  // The table waits for the scroller ref, which is set after the first render.
  const { rerender } = render(page);
  rerender(React.cloneElement(page));

  folders.forEach(({ path }) => fireEvent.click(screen.getByLabelText(path)));
  fireEvent.click(screen.getByText('Import'));

  const calls = jest.mocked(createAjaxRequest).mock.calls;

  expect(calls).toHaveLength(1);
  expect(calls[0]?.[0]).toMatchObject({ url: '/game/import', method: 'POST' });

  return JSON.parse(calls[0]?.[0].data as string).map(
    (game: { path: string }) => game.path
  );
}

describe('ImportGame', () => {
  beforeEach(() => {
    jest.mocked(createAjaxRequest).mockClear();
  });

  it('should import every selected folder', () => {
    expect(
      importAll([
        { path: '/games/PC/Celeste', steamAppId: 504230 },
        { path: '/games/PC/Hades', steamAppId: 1145360 },
        { path: '/games/PC/Portal', steamAppId: 400 },
      ])
    ).toEqual(['/games/PC/Celeste', '/games/PC/Hades', '/games/PC/Portal']);
  });

  it('should import the same title once per platform', () => {
    expect(
      importAll([
        { path: '/games/PC/Hades', steamAppId: 1145360 },
        { path: '/games/Switch/Hades', steamAppId: 1145360 },
      ])
    ).toEqual(['/games/PC/Hades', '/games/Switch/Hades']);
  });

  it('should import a title only once for one platform', () => {
    expect(
      importAll([
        { path: '/games/PC/Hades', steamAppId: 1145360 },
        { path: '/games/PC/Hades (2020)', steamAppId: 1145360 },
      ])
    ).toEqual(['/games/PC/Hades']);
  });

  it('should keep one row per folder when the page is opened again', () => {
    const store = createTestStore();
    const celeste = { path: '/games/PC/Celeste', steamAppId: 504230 };
    const hades = { path: '/games/PC/Hades', steamAppId: 1145360 };
    const portal = { path: '/games/PC/Portal', steamAppId: 400 };

    loadFolders(store, [celeste, hades, portal]);
    store.dispatch(clearImportGame());
    loadFolders(store, [hades, portal]);
    // Lookup results update the rows again, by the index they were stored at.
    loadFolders(store, [hades, portal]);

    expect(getItems(store).map(({ id }) => id)).toEqual([
      hades.path,
      portal.path,
    ]);
  });
});
