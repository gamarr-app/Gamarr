import { createSelector, Selector } from 'reselect';
import AppState from 'App/State/AppState';
import createClientSideCollectionSelector from './createClientSideCollectionSelector';
import createDeepEqualSelector from './createDeepEqualSelector';

interface DiscoverGameItem {
  id: number;
  igdbId: number;
  sortTitle: string;
}

interface DiscoverGameResult {
  items: DiscoverGameItem[];
  [key: string]: unknown;
}

interface GameWithIgdbId {
  id: number;
  igdbId: number;
  sortTitle: string;
  [key: string]: unknown;
}

function createUnoptimizedSelector(uiSection: string) {
  return createSelector(
    createClientSideCollectionSelector('games', uiSection),
    (games): DiscoverGameResult => {
      const items = (games.items as GameWithIgdbId[]).map((s) => {
        const { id, igdbId, sortTitle } = s;

        return {
          id,
          igdbId,
          sortTitle,
        };
      });

      return {
        ...games,
        items,
      };
    }
  );
}

function createDiscoverGameClientSideCollectionItemsSelector(
  uiSection: string
): Selector<AppState, DiscoverGameResult> {
  return createDeepEqualSelector(
    createUnoptimizedSelector(uiSection),
    (games) => games
  );
}

export default createDiscoverGameClientSideCollectionItemsSelector;
