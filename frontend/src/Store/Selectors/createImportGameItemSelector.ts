import _ from 'lodash';
import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import Game, { GameMonitor } from 'Game/Game';
import isExistingGameHelper from 'Utilities/Game/isExistingGame';
import createAllGamesSelector from './createAllGamesSelector';

interface ImportGameItemProps {
  id: string;
}

interface SelectedGame {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  [key: string]: unknown;
}

interface ImportGameItem {
  id: string;
  selectedGame?: SelectedGame;
  [key: string]: unknown;
}

interface ImportGameItemResult {
  defaultMonitor: GameMonitor;
  defaultQualityProfileId: number;
  isExistingGame: boolean;
  [key: string]: unknown;
}

function createImportGameItemSelector() {
  return createSelector(
    (_state: AppState, { id }: ImportGameItemProps) => id,
    (state: AppState) => state.addGame,
    (state: AppState) => state.importGame,
    createAllGamesSelector(),
    (id, addGame, importGame, games: Game[]): ImportGameItemResult => {
      const item = _.find(importGame.items, { id }) || {};
      const selectedGame = (item as ImportGameItem).selectedGame;

      // An id of 0 is "unknown": Steam-only and RAWG-only results all carry
      // igdbId 0 and must not match every library game that also has none.
      const isExistingGame = isExistingGameHelper(games, selectedGame);

      return {
        defaultMonitor: addGame.defaults.monitor,
        defaultQualityProfileId: addGame.defaults.qualityProfileId,
        ...item,
        isExistingGame,
      };
    }
  );
}

export default createImportGameItemSelector;
