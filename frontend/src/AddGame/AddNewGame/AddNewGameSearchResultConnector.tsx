import { connect } from 'react-redux';
import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import { GameFile } from 'GameFile/GameFile';
import createAllGamesSelector from 'Store/Selectors/createAllGamesSelector';
import createDimensionsSelector from 'Store/Selectors/createDimensionsSelector';
import createExistingGameSelector from 'Store/Selectors/createExistingGameSelector';
import isExistingGame from 'Utilities/Game/isExistingGame';
import AddNewGameSearchResult, {
  AddNewGameSearchResultProps,
} from './AddNewGameSearchResult';

// Props provided by the parent component (own props)
export type OwnProps = Omit<
  AddNewGameSearchResultProps,
  | 'existingGameId'
  | 'isExistingGame'
  | 'isInLibrary'
  | 'isSmallScreen'
  | 'gameFile'
  | 'gameRuntimeFormat'
> & {
  internalId?: number;
};

interface StateProps {
  existingGameId?: number;
  isExistingGame: boolean;
  isInLibrary: boolean;
  isSmallScreen: boolean;
  gameFile?: GameFile;
  gameRuntimeFormat: string;
}

function createMapStateToProps() {
  const existingGameSelector = createExistingGameSelector();

  return createSelector(
    // A title already in the library comes back from the lookup as its library
    // entry, with that entry's platform. That isn't the platform being added,
    // so only the platforms the title ships on count here.
    (state: AppState, { igdbId, steamAppId, rawgId, platforms }: OwnProps) =>
      existingGameSelector(state, { igdbId, steamAppId, rawgId, platforms }),
    createAllGamesSelector(),
    (_state: AppState, { igdbId }: OwnProps) => igdbId,
    (_state: AppState, { steamAppId }: OwnProps) => steamAppId,
    (_state: AppState, { rawgId }: OwnProps) => rawgId,
    createDimensionsSelector(),
    (state: AppState) => state.gameFiles.items,
    (_state: AppState, { internalId }: OwnProps) => internalId,
    (state: AppState) => state.settings.ui.item.gameRuntimeFormat,
    (
      isFullyAdded,
      allGames,
      igdbId,
      steamAppId,
      rawgId,
      dimensions,
      gameFiles,
      internalId,
      gameRuntimeFormat
    ): StateProps => {
      const gameFile = gameFiles.find(
        (item) => internalId && internalId > 0 && item.gameId === internalId
      );

      return {
        existingGameId: internalId,
        isExistingGame: isFullyAdded,
        isInLibrary: isExistingGame(allGames, { igdbId, steamAppId, rawgId }),
        isSmallScreen: dimensions.isSmallScreen,
        gameFile,
        gameRuntimeFormat,
      };
    }
  );
}

export default connect<StateProps, Record<string, never>, OwnProps, AppState>(
  createMapStateToProps
)(AddNewGameSearchResult);
