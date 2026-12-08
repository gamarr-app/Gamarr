import _ from 'lodash';
import { Dispatch } from 'redux';
import { createAction } from 'redux-actions';
import { batchActions } from 'redux-batched-actions';
import AppState from 'App/State/AppState';
import { createThunk, handleThunks } from 'Store/thunks';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import getNewGame, { NewGamePayload } from 'Utilities/Game/getNewGame';
import isExistingGame, {
  findGameByIdentity,
  getGameRowId,
  hasGameIdentity,
} from 'Utilities/Game/isExistingGame';
import getSectionState from 'Utilities/State/getSectionState';
import updateSectionState from 'Utilities/State/updateSectionState';
import translate from 'Utilities/String/translate';
import { set, update, updateItem } from './baseActions';
import createHandleActions from './Creators/createHandleActions';
import createSetSettingValueReducer from './Creators/Reducers/createSetSettingValueReducer';

//
// Variables

export const section = 'addGame';
let abortCurrentRequest: (() => void) | null = null;

//
// State

interface AddGameDefaults {
  rootFolderPath: string;
  monitor: string;
  monitorUpdates: boolean;
  qualityProfileId: number;
  minimumAvailability: string;
  searchForGame: boolean;
  platform: string;
  tags: number[];
}

export interface AddGameState {
  isFetching: boolean;
  isPopulated: boolean;
  error: unknown;
  isAdding: boolean;
  isAdded: boolean;
  addError: unknown;
  items: unknown[];
  defaults: AddGameDefaults;
}

export const defaultState: AddGameState = {
  isFetching: false,
  isPopulated: false,
  error: null,
  isAdding: false,
  isAdded: false,
  addError: null,
  items: [],

  defaults: {
    rootFolderPath: '',
    monitor: 'gameOnly',
    monitorUpdates: true,
    qualityProfileId: 0,
    minimumAvailability: 'released',
    searchForGame: true,
    platform: 'unknown',
    tags: [],
  },
};

export const persistState = ['addGame.defaults'];

//
// Actions Types

export const LOOKUP_GAME = 'addGame/lookupGame';
export const ADD_GAME = 'addGame/addGame';
export const SET_ADD_GAME_VALUE = 'addGame/setAddGameValue';
export const CLEAR_ADD_GAME = 'addGame/clearAddGame';
export const SET_ADD_GAME_DEFAULT = 'addGame/setAddGameDefault';

//
// Action Creators

interface LookupGamePayload {
  term: string;
}

interface AddGamePayload extends NewGamePayload {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
}

interface AddableGame {
  id?: number;
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  collection?: { igdbId: number };
}

interface SetAddGameValuePayload {
  [key: string]: unknown;
}

export const lookupGame = createThunk(LOOKUP_GAME);
export const addGame = createThunk(ADD_GAME);
export const clearAddGame = createAction(CLEAR_ADD_GAME);
export const setAddGameDefault =
  createAction<Partial<AddGameDefaults>>(SET_ADD_GAME_DEFAULT);

export const setAddGameValue = createAction(
  SET_ADD_GAME_VALUE,
  (payload: SetAddGameValuePayload) => {
    return {
      section,
      ...payload,
    };
  }
);

//
// Action Handlers

export const actionHandlers = handleThunks({
  [LOOKUP_GAME]: function (
    _getState: () => AppState,
    payload: LookupGamePayload,
    dispatch: Dispatch
  ) {
    dispatch(set({ section, isFetching: true, items: [], isPopulated: false }));

    if (abortCurrentRequest) {
      abortCurrentRequest();
    }

    const { request, abortRequest } = createAjaxRequest({
      url: '/game/lookup',
      data: {
        term: payload.term,
      },
    });

    abortCurrentRequest = abortRequest;

    request.done(
      (
        data: Array<{
          id: number;
          igdbId: number;
          steamAppId?: number;
          rawgId?: number;
          [key: string]: unknown;
        }>
      ) => {
        // Rows are identified by whichever id they carry: igdbId is 0 for
        // every Steam-only and RAWG-only result, and rows sharing an id would
        // overwrite each other in the store.
        const mappedData = data.map((game) => ({
          ...game,
          internalId: game.id,
          id: getGameRowId(game) ?? game.id,
        }));

        dispatch(
          batchActions([
            update({ section, data: mappedData }),

            set({
              section,
              isFetching: false,
              isPopulated: true,
              error: null,
            }),
          ])
        );
      }
    );

    request.fail((xhr: { aborted?: boolean }) => {
      dispatch(
        set({
          section,
          isFetching: false,
          isPopulated: false,
          error: xhr.aborted ? null : xhr,
        })
      );
    });
  },

  [ADD_GAME]: function (
    getState: () => AppState,
    payload: AddGamePayload,
    dispatch: Dispatch
  ) {
    dispatch(set({ section, isAdding: true, addError: null }));

    const libraryGames = getState().games.items;

    // Adding another platform from a game's own page has no search result, the
    // library entry identifies the title just as well.
    const searchResults = getState().addGame.items as AddableGame[];
    const items: AddableGame[] = [...searchResults, ...libraryGames];

    // Pressing Add must never do nothing: a result that can't be found, or
    // that carries no id to add it by, is an error the user sees.
    const failWith = (message: string) => {
      dispatch(
        set({
          section,
          isAdding: false,
          isAdded: false,
          addError: { message },
        })
      );
    };

    if (!hasGameIdentity(payload)) {
      failWith(translate('AddGameNoId'));
      return;
    }

    // Find by IGDB id, Steam app id or RAWG id, whichever the game has
    const foundGame = findGameByIdentity(items, payload);

    if (!foundGame) {
      failWith(translate('AddGameNotFound'));
      return;
    }

    if (!hasGameIdentity(foundGame)) {
      failWith(translate('AddGameNoId'));
      return;
    }

    // The id the search result is stored under, to flip it to "existing"
    // once added
    const searchResultId = findGameByIdentity(searchResults, payload)?.id;

    const isInLibrary = isExistingGame(libraryGames, foundGame);

    // A title already in the library carries its existing entry's path, the new
    // entry gets its own from the chosen root folder.
    const gameWithId = {
      ..._.cloneDeep(foundGame),
      id: 0,
      path: undefined,
    };
    const newGame = getNewGame(gameWithId, payload);

    const promise = createAjaxRequest({
      url: '/game',
      method: 'POST',
      dataType: 'json',
      contentType: 'application/json',
      data: JSON.stringify(newGame),
    }).request;

    promise.done(
      (data: {
        id: number;
        igdbId: number;
        steamAppId?: number;
        rawgId?: number;
        images?: unknown;
        [key: string]: unknown;
      }) => {
        const clonedData = _.cloneDeep(data);
        const updatedItem: {
          internalId: number;
          id: number;
          images?: unknown;
          [key: string]: unknown;
        } = {
          ...clonedData,
          internalId: clonedData.id,
          id: searchResultId ?? getGameRowId(data) ?? data.id,
        };
        delete updatedItem.images;

        const actions = [
          updateItem({ section: 'games', ...data }),
          updateItem({
            section: 'addGame',
            updateOnly: true,
            ...updatedItem,
          }),

          set({
            section,
            isAdding: false,
            isAdded: true,
            addError: null,
          }),
        ];

        // Another platform of an owned title doesn't fill a gap in a collection
        if (!newGame.collection || isInLibrary) {
          dispatch(batchActions(actions));
          return;
        }

        const state = getState();
        const collectionToUpdate = state.gameCollections.items.find(
          (collection) => collection.igdbId === newGame.collection!.igdbId
        );

        if (collectionToUpdate) {
          const collectionData = {
            ...collectionToUpdate,
            missingGames: Math.max(0, collectionToUpdate.missingGames - 1),
          };
          actions.push(
            updateItem({ section: 'gameCollections', ...collectionData })
          );
        }

        dispatch(batchActions(actions));
      }
    );

    promise.fail((xhr: unknown) => {
      dispatch(
        set({
          section,
          isAdding: false,
          isAdded: false,
          addError: xhr,
        })
      );
    });
  },
});

//
// Reducers

export const reducers = createHandleActions(
  {
    [SET_ADD_GAME_VALUE]: createSetSettingValueReducer(section),

    [SET_ADD_GAME_DEFAULT]: function (
      state: AddGameState,
      { payload }: { payload: Partial<AddGameDefaults> }
    ) {
      const newState = getSectionState<AddGameState>(state, section);

      newState.defaults = {
        ...newState.defaults,
        ...payload,
      };

      return updateSectionState(state, section, newState);
    },

    [CLEAR_ADD_GAME]: function (state: AddGameState) {
      const { defaults, ...otherDefaultState } = defaultState;

      return Object.assign({}, state, otherDefaultState);
    },
  },
  defaultState,
  section
);
