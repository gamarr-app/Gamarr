import _ from 'lodash';
import React from 'react';
import { Dispatch } from 'redux';
import { createAction } from 'redux-actions';
import { batchActions } from 'redux-batched-actions';
import AppState from 'App/State/AppState';
import IconButton from 'Components/Link/IconButton';
import GameType from 'Game/Game';
import gameEntities from 'Game/gameEntities';
import { icons, sortDirections } from 'Helpers/Props';
import createSetClientSideCollectionSortReducer from 'Store/Actions/Creators/Reducers/createSetClientSideCollectionSortReducer';
import createSetTableOptionReducer from 'Store/Actions/Creators/Reducers/createSetTableOptionReducer';
import { createThunk, handleThunks } from 'Store/thunks';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import translate from 'Utilities/String/translate';
import { removeItem, set, updateItem } from './baseActions';
import createFetchHandler from './Creators/createFetchHandler';
import createHandleActions from './Creators/createHandleActions';
import createRemoveItemHandler from './Creators/createRemoveItemHandler';

interface GameFile {
  id: number;
  gameFileId?: number;
  qualityCutoffNotMet?: boolean;
  customFormats?: unknown[];
  customFormatScore?: number;
  languages?: unknown[];
  quality?: unknown;
  edition?: string;
  releaseGroup?: string;
  version?: string;
  indexerFlags?: number;
  [key: string]: unknown;
}

interface Column {
  name: string;
  label?: (() => string) | React.ReactNode;
  columnLabel?: () => string;
  isVisible: boolean;
  isSortable?: boolean;
  isModifiable?: boolean;
}

interface DeletePayload {
  id: number;
  gameEntity?: string;
}

interface DeleteFilesPayload {
  gameFileIds: number[];
}

interface UpdateFilesPayload {
  files: GameFile[];
}

//
// Variables

export const section = 'gameFiles';

// A component, so the label is translated when it renders. Translations aren't
// loaded yet when this module is.
function TableOptionsIcon() {
  return React.createElement(IconButton, {
    name: icons.ADVANCED_SETTINGS,
    'aria-label': translate('TableOptionsButton'),
  });
}

//
// State

export const defaultState = {
  isFetching: false,
  isPopulated: false,
  error: null as unknown,
  isDeleting: false,
  deleteError: null as unknown,
  isSaving: false,
  saveError: null as unknown,
  sortKey: 'relativePath',
  sortDirection: sortDirections.ASCENDING,
  items: [] as GameFile[],

  columns: [
    {
      name: 'relativePath',
      label: () => translate('RelativePath'),
      isVisible: true,
      isSortable: true,
    },
    {
      name: 'componentTitle',
      label: () => translate('Component'),
      isVisible: true,
      isSortable: true,
    },
    {
      name: 'size',
      label: () => translate('Size'),
      isVisible: true,
      isSortable: true,
    },
    {
      name: 'languages',
      label: () => translate('Languages'),
      isVisible: true,
    },
    {
      name: 'releaseGroup',
      label: () => translate('ReleaseGroup'),
      isVisible: true,
    },
    {
      name: 'version',
      label: () => translate('Version'),
      isVisible: true,
    },
    {
      name: 'dateAdded',
      label: () => translate('Added'),
      isVisible: false,
      isSortable: true,
    },
    {
      name: 'actions',
      columnLabel: () => translate('Actions'),
      label: React.createElement(TableOptionsIcon),
      isVisible: true,
      isModifiable: false,
    },
  ] as Column[],
};

export const persistState = [
  'gameFiles.columns',
  'gameFiles.sortDirection',
  'gameFiles.sortKey',
];

//
// Actions Types

export const FETCH_GAME_FILES = 'gameFiles/fetchGameFiles';
export const DELETE_GAME_FILE = 'gameFiles/deleteGameFile';
export const DELETE_GAME_FILES = 'gameFiles/deleteGameFiles';
export const UPDATE_GAME_FILES = 'gameFiles/updateGameFiles';
export const CLEAR_GAME_FILES = 'gameFiles/clearGameFiles';
export const SET_GAME_FILES_SORT = 'gameFiles/setGameFilesSort';
export const SET_GAME_FILES_TABLE_OPTION = 'gameFiles/setGameFilesTableOption';

//
// Action Creators

export const fetchGameFiles = createThunk(FETCH_GAME_FILES);
export const deleteGameFile = createThunk(DELETE_GAME_FILE);
export const deleteGameFiles = createThunk(DELETE_GAME_FILES);
export const updateGameFiles = createThunk(UPDATE_GAME_FILES);
export const clearGameFiles = createAction(CLEAR_GAME_FILES);
export const setGameFilesSort = createAction(SET_GAME_FILES_SORT);
export const setGameFilesTableOption = createAction(
  SET_GAME_FILES_TABLE_OPTION
);

//
// Helpers

const deleteGameFileHelper = createRemoveItemHandler(section, '/gameFile');

//
// Action Handlers

export const actionHandlers = handleThunks({
  [FETCH_GAME_FILES]: createFetchHandler(section, '/gameFile'),

  [DELETE_GAME_FILE]: function (
    getState: () => AppState,
    payload: DeletePayload,
    dispatch: Dispatch
  ) {
    const { id: gameFileId, gameEntity = gameEntities.GAMES } = payload;

    const gameSection = _.last(gameEntity.split('.'));
    const deletePromise = deleteGameFileHelper(getState, payload, dispatch);

    deletePromise.done(() => {
      const games = getState().games.items;
      const gamesWithRemovedFiles = _.filter(games, {
        gameFileId,
      }) as GameType[];

      dispatch(
        batchActions([
          ...gamesWithRemovedFiles.map((game) => {
            return updateItem({
              section: gameSection as string,
              ...game,
              gameFileId: 0,
              hasFile: false,
            });
          }),
        ])
      );
    });
  },

  [DELETE_GAME_FILES]: function (
    getState: () => AppState,
    payload: DeleteFilesPayload,
    dispatch: Dispatch
  ) {
    const { gameFileIds } = payload;

    dispatch(set({ section, isDeleting: true }));

    const promise = createAjaxRequest({
      url: '/gameFile/bulk',
      method: 'DELETE',
      dataType: 'json',
      data: JSON.stringify({ gameFileIds }),
    }).request;

    promise.done(() => {
      const games = getState().games.items;
      const gamesWithRemovedFiles = gameFileIds.reduce(
        (acc: GameType[], gameFileId) => {
          acc.push(...(_.filter(games, { gameFileId }) as GameType[]));

          return acc;
        },
        []
      );

      dispatch(
        batchActions([
          ...gameFileIds.map((id) => {
            return removeItem({ section, id });
          }),

          ...gamesWithRemovedFiles.map((game) => {
            return updateItem({
              section: 'games',
              ...game,
              gameFileId: 0,
              hasFile: false,
            });
          }),

          set({
            section,
            isDeleting: false,
            deleteError: null,
          }),
        ])
      );
    });

    promise.fail((xhr: unknown) => {
      dispatch(
        set({
          section,
          isDeleting: false,
          deleteError: xhr,
        })
      );
    });
  },

  [UPDATE_GAME_FILES]: function (
    _getState: () => AppState,
    payload: UpdateFilesPayload,
    dispatch: Dispatch
  ) {
    const { files } = payload;

    dispatch(set({ section, isSaving: true }));

    const requestData = files;

    const promise = createAjaxRequest({
      url: '/gameFile/bulk',
      method: 'PUT',
      dataType: 'json',
      data: JSON.stringify(requestData),
    }).request;

    promise.done((data: GameFile[]) => {
      dispatch(
        batchActions([
          ...files.map((file) => {
            const id = file.id;
            const props: Partial<GameFile> = {};
            const gameFile = data.find((f) => f.id === id);

            if (gameFile) {
              props.qualityCutoffNotMet = gameFile.qualityCutoffNotMet;
              props.customFormats = gameFile.customFormats;
              props.customFormatScore = gameFile.customFormatScore;
              props.languages = gameFile.languages;
              props.quality = gameFile.quality;
              props.edition = gameFile.edition;
              props.releaseGroup = gameFile.releaseGroup;
              props.version = gameFile.version;
              props.indexerFlags = gameFile.indexerFlags;
            }

            return updateItem({
              section,
              id,
              ...props,
            });
          }),

          set({
            section,
            isSaving: false,
            saveError: null,
          }),
        ])
      );
    });

    promise.fail((xhr: unknown) => {
      dispatch(
        set({
          section,
          isSaving: false,
          saveError: xhr,
        })
      );
    });
  },
});

//
// Reducers

export const reducers = createHandleActions(
  {
    [SET_GAME_FILES_TABLE_OPTION]: createSetTableOptionReducer(section),

    [CLEAR_GAME_FILES]: (state: typeof defaultState) => {
      return Object.assign({}, state, {
        isFetching: false,
        isPopulated: false,
        error: null,
        isDeleting: false,
        deleteError: null,
        isSaving: false,
        saveError: null,
        items: [],
      });
    },

    [SET_GAME_FILES_SORT]: createSetClientSideCollectionSortReducer(section),
  },
  defaultState,
  section
);
