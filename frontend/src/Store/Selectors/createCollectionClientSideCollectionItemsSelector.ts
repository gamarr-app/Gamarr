import { createSelector, Selector } from 'reselect';
import AppState, { CustomFilter } from 'App/State/AppState';
import GameCollection from 'typings/GameCollection';
import createClientSideCollectionSelector from './createClientSideCollectionSelector';
import createDeepEqualSelector from './createDeepEqualSelector';

export interface CollectionItem {
  id: number;
  sortTitle: string;
  [key: string]: unknown;
}

export interface CollectionResult {
  items: CollectionItem[];
  totalItems: number;
  customFilters: CustomFilter[];
  [key: string]: unknown;
}

function createUnoptimizedSelector(uiSection: string) {
  return createSelector(
    createClientSideCollectionSelector<GameCollection>(
      'gameCollections',
      uiSection
    ),
    (games): CollectionResult => {
      const items = games.items.map((s) => {
        const { id, sortTitle } = s;

        return {
          id,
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

function createCollectionClientSideCollectionItemsSelector(
  uiSection: string
): Selector<AppState, CollectionResult> {
  return createDeepEqualSelector(
    createUnoptimizedSelector(uiSection),
    (games) => games
  );
}

export default createCollectionClientSideCollectionItemsSelector;
