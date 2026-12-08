import { createSelector, Selector } from 'reselect';
import { Error } from 'App/State/AppSectionState';
import AppState, { CustomFilter, Filter } from 'App/State/AppState';
import Column from 'Components/Table/Column';
import Game from 'Game/Game';
import { SortDirection } from 'Helpers/Props/sortDirections';
import createClientSideCollectionSelector from './createClientSideCollectionSelector';
import createDeepEqualSelector from './createDeepEqualSelector';

export interface GameIndexItem {
  id: number;
  sortTitle: string;
  collectionId?: number;
  // Stable identity fields for platform-entry grouping (#150). Leave volatile
  // fields (hasFile, monitored) out: the whole index re-renders whenever any of
  // these change.
  steamAppId?: number;
  igdbId?: number;
  rawgId?: number;
  year?: number;
  platform?: string;
}

export interface GameClientSideCollectionItemsState {
  isFetching: boolean;
  isPopulated: boolean;
  error: Error;
  items: GameIndexItem[];
  sortKey: string;
  sortDirection: SortDirection;
  selectedFilterKey: string;
  filters: Filter[];
  customFilters: CustomFilter[];
  totalItems: number;
  view: string;
  columns: Column[];
}

function createUnoptimizedSelector(uiSection: string) {
  return createSelector(
    createClientSideCollectionSelector<Game>('games', uiSection),
    (games): GameClientSideCollectionItemsState => {
      const items = games.items.map((s) => {
        const {
          id,
          sortTitle,
          collection,
          steamAppId,
          igdbId,
          rawgId,
          year,
          platform,
        } = s;

        return {
          id,
          sortTitle,
          collectionId: collection?.igdbId,
          steamAppId,
          igdbId,
          rawgId,
          year,
          platform,
        };
      });

      return {
        ...games,
        items,
      } as GameClientSideCollectionItemsState;
    }
  );
}

function createGameClientSideCollectionItemsSelector(
  uiSection: string
): Selector<AppState, GameClientSideCollectionItemsState> {
  // The result carries the view, columns, sort and filter as well as the items,
  // so all of it has to be compared: comparing only the items left the index
  // showing the old view after another one was picked.
  return createDeepEqualSelector(
    createUnoptimizedSelector(uiSection),
    (games) => games
  );
}

export default createGameClientSideCollectionItemsSelector;
