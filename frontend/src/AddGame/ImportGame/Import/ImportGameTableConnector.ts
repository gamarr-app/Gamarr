import { connect, ConnectedProps } from 'react-redux';
import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import { AddGameState } from 'Store/Actions/addGameActions';
import {
  queueLookupGame,
  setImportGameValue,
} from 'Store/Actions/importGameActions';
import createAllGamesSelector from 'Store/Selectors/createAllGamesSelector';
import createPlatformRootFoldersSelector from 'Store/Selectors/createPlatformRootFoldersSelector';
import { AppDispatch } from 'Store/thunks';
import ImportGameTable from './ImportGameTable';

interface AddGameAppState {
  addGame: AddGameState;
}

function createMapStateToProps() {
  return createSelector(
    (state: AppState & AddGameAppState) => state.addGame,
    (state: AppState) => state.importGame,
    (state: AppState) => state.app.dimensions,
    createAllGamesSelector(),
    createPlatformRootFoldersSelector(),
    (addGame, importGame, dimensions, allGames, platformRootFolders) => {
      return {
        defaultMonitor: addGame.defaults.monitor,
        defaultQualityProfileId: addGame.defaults.qualityProfileId,
        defaultMinimumAvailability: addGame.defaults.minimumAvailability,
        items: importGame.items,
        platformRootFolders,
        isSmallScreen: dimensions.isSmallScreen,
        allGames,
      };
    }
  );
}

function createMapDispatchToProps(dispatch: AppDispatch) {
  return {
    onGameLookup(id: string, path: string, relativePath: string, term: string) {
      dispatch(
        queueLookupGame({
          id,
          path,
          relativePath,
          term,
        })
      );
    },

    onSetImportGameValue(values: { id: string; [key: string]: unknown }) {
      dispatch(setImportGameValue(values));
    },
  };
}

const connector = connect(createMapStateToProps, createMapDispatchToProps);

export type ImportGameTableConnectorProps = ConnectedProps<typeof connector>;

export default connector(ImportGameTable);
