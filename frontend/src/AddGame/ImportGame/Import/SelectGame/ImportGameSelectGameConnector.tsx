import _ from 'lodash';
import { useCallback, useMemo } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import Game from 'Game/Game';
import {
  queueLookupGame,
  setImportGameValue,
} from 'Store/Actions/importGameActions';
import createAllGamesSelector from 'Store/Selectors/createAllGamesSelector';
import createPlatformRootFoldersSelector from 'Store/Selectors/createPlatformRootFoldersSelector';
import {
  getImportPlatform,
  isExistingGameOnPlatform,
} from 'Utilities/Game/isExistingGame';
import ImportGameSelectGame from './ImportGameSelectGame';

interface SelectedGame {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  title: string;
  year: number;
  studio?: string;
  [key: string]: unknown;
}

interface GameItem {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  title: string;
  year: number;
  studio?: string;
}

interface ImportGameItem {
  id: string;
  term?: string;
  selectedGame?: SelectedGame;
  isSuggestion?: boolean;
  items?: GameItem[];
  isFetching?: boolean;
  isPopulated?: boolean;
  isQueued?: boolean;
  error?: { responseJSON?: { message?: string } };
  [key: string]: unknown;
}

interface ImportGameSelectGameConnectorProps {
  id: string;
}

function ImportGameSelectGameConnector(
  props: ImportGameSelectGameConnectorProps
) {
  const { id } = props;

  const dispatch = useDispatch();

  const selector = useMemo(
    () =>
      createSelector(
        (state: AppState) => state.importGame.isLookingUpGame,
        (state: AppState) => state.addGame,
        (state: AppState) => state.importGame,
        createAllGamesSelector(),
        createPlatformRootFoldersSelector(),
        (
          isLookingUpGame,
          addGame,
          importGame,
          games: Game[],
          platformRootFolders
        ) => {
          const item =
            (_.find(importGame.items, { id }) as unknown as ImportGameItem) ||
            {};
          const selectedGame = item.selectedGame;
          const platform = getImportPlatform(
            platformRootFolders,
            (item as { path?: string }).path,
            selectedGame as { platforms?: { family?: string }[] } | undefined
          );
          const isExistingGame = isExistingGameOnPlatform(
            games,
            selectedGame,
            platform
          );

          return {
            isLookingUpGame,
            defaultMonitor: addGame.defaults.monitor,
            defaultQualityProfileId: addGame.defaults.qualityProfileId,
            ...item,
            isExistingGame,
            platform,
          };
        }
      ),
    [id]
  );

  const {
    isLookingUpGame,
    term,
    items,
    selectedGame,
    isSuggestion,
    isExistingGame,
    platform,
    isFetching,
    isPopulated,
    error,
    isQueued,
  } = useSelector(selector) as {
    isLookingUpGame: boolean;
    term?: string;
    items?: GameItem[];
    selectedGame?: SelectedGame;
    isSuggestion?: boolean;
    isExistingGame: boolean;
    platform?: string;
    isFetching?: boolean;
    isPopulated?: boolean;
    error?: { responseJSON?: { message?: string } };
    isQueued?: boolean;
  };

  const onSearchInputChange = useCallback(
    (newTerm: string) => {
      dispatch(
        queueLookupGame({
          id,
          term: newTerm,
          topOfQueue: true,
        })
      );
    },
    [dispatch, id]
  );

  // Take the result itself rather than looking it back up by id: every
  // Steam-sourced lookup row has `igdbId: 0`, so a find-by-igdbId would always
  // return the first result no matter which one the user clicked.
  const onGameSelect = useCallback(
    (game: GameItem) => {
      dispatch(
        setImportGameValue({
          id,
          selectedGame: game,
          isSuggestion: false,
        })
      );
    },
    [dispatch, id]
  );

  return (
    <ImportGameSelectGame
      id={id}
      initialTerm={term ?? ''}
      isLookingUpGame={isLookingUpGame || false}
      items={items || []}
      selectedGame={selectedGame}
      isSuggestion={isSuggestion ?? false}
      isExistingGame={isExistingGame || false}
      platform={platform}
      isFetching={isFetching ?? true}
      isPopulated={isPopulated ?? false}
      error={error}
      isQueued={isQueued ?? true}
      onSearchInputChange={onSearchInputChange}
      onGameSelect={onGameSelect}
    />
  );
}

export default ImportGameSelectGameConnector;
