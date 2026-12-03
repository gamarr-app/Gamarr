import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import { isExistingGameOnPlatform } from 'Utilities/Game/isExistingGame';
import createAllGamesSelector from './createAllGamesSelector';

interface ExistingGameProps {
  igdbId: number;
  steamAppId?: number;
  // The platform being added, when the caller knows it (Library Import infers
  // it from the platform root folder).
  platform?: string;
  // The platforms the lookup result ships on.
  platforms?: { family?: string }[];
}

// The same title may be in the library once per platform, so a result only
// counts as existing when the library covers the platform being added.
function createExistingGameSelector() {
  return createSelector(
    (_: AppState, { igdbId }: ExistingGameProps) => igdbId,
    (_: AppState, { steamAppId }: ExistingGameProps) => steamAppId,
    (_: AppState, { platform }: ExistingGameProps) => platform,
    (_: AppState, { platforms }: ExistingGameProps) => platforms,
    createAllGamesSelector(),
    (igdbId, steamAppId, platform, platforms, games) =>
      isExistingGameOnPlatform(
        games,
        { igdbId, steamAppId },
        platform,
        platforms
      )
  );
}

export default createExistingGameSelector;
