import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import { PlatformRootFolderItem } from 'Store/Actions/settingsActions';

const EMPTY: PlatformRootFolderItem[] = [];

// The settings slice isn't part of the typed SettingsAppState; it is fetched
// by fetchPlatformRootFolders and stays empty until then.
function createPlatformRootFoldersSelector() {
  return createSelector(
    (state: AppState) =>
      (
        state.settings as unknown as {
          platformRootFolders?: { items?: PlatformRootFolderItem[] };
        }
      ).platformRootFolders?.items ?? EMPTY,
    (items) => items
  );
}

export default createPlatformRootFoldersSelector;
