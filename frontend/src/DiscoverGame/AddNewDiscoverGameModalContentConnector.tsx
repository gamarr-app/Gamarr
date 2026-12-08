import { useCallback, useEffect, useMemo } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { createSelector } from 'reselect';
import AddNewGameModalContent from 'AddGame/AddNewGame/AddNewGameModalContent';
import { Error } from 'App/State/AppSectionState';
import { Image } from 'Game/Game';
import usePrevious from 'Helpers/Hooks/usePrevious';
import { set } from 'Store/Actions/baseActions';
import { addGame, setAddGameDefault } from 'Store/Actions/discoverGameActions';
import createDimensionsSelector from 'Store/Selectors/createDimensionsSelector';
import createSystemStatusSelector from 'Store/Selectors/createSystemStatusSelector';
import selectSettings from 'Store/Selectors/selectSettings';
import { InputChanged } from 'typings/inputs';
import getAddGameErrorMessages from 'Utilities/Game/getAddGameErrorMessages';

interface DiscoverGameDefaults {
  rootFolderPath: string;
  monitor: string;
  monitorUpdates: boolean;
  qualityProfileId: number;
  minimumAvailability: string;
  searchForGame: boolean;
  platform: string;
  tags: number[];
}

interface DiscoverGameState {
  isAdding: boolean;
  addError: Error | undefined;
  defaults: DiscoverGameDefaults;
}

interface AppState {
  discoverGame: DiscoverGameState;
}

interface AddNewDiscoverGameModalContentConnectorProps {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  title: string;
  year?: number;
  overview?: string;
  images?: Image[];
  folder?: string;
  onModalClose: (didAdd?: boolean) => void;
}

function AddNewDiscoverGameModalContentConnector({
  igdbId,
  steamAppId,
  rawgId,
  title,
  year,
  overview,
  images,
  folder = '',
  onModalClose,
}: AddNewDiscoverGameModalContentConnectorProps) {
  const dispatch = useDispatch();

  const mapStateSelector = useMemo(
    () =>
      createSelector(
        (state: AppState) => state.discoverGame,
        createDimensionsSelector(),
        createSystemStatusSelector(),
        (discoverGameState, dimensions, systemStatus) => {
          const { isAdding, addError, defaults } = discoverGameState;

          const { settings, validationErrors } = selectSettings(
            defaults,
            {},
            addError
          );

          return {
            isAdding,
            addError,
            addErrorMessages: getAddGameErrorMessages(
              addError,
              validationErrors
            ),
            isSmallScreen: dimensions.isSmallScreen,
            isWindows: systemStatus.isWindows,
            settings,
          };
        }
      ),
    []
  );

  const selectorResult = useSelector(mapStateSelector);

  const {
    isAdding,
    addError,
    addErrorMessages,
    isSmallScreen,
    isWindows,
    settings,
  } = selectorResult;

  // The error of an earlier failed add belongs to that game, not this one.
  useEffect(() => {
    dispatch(set({ section: 'discoverGame', addError: null }));
  }, [dispatch]);

  // Close once the add worked, rather than on press: a failed add keeps the
  // dialog open and says why.
  const wasAdding = usePrevious(isAdding);

  useEffect(() => {
    if (wasAdding && !isAdding && !addError) {
      onModalClose(true);
    }
  }, [wasAdding, isAdding, addError, onModalClose]);

  // selectSettings returns PendingSection<DiscoverGameDefaults> which has the same
  // shape as FormValue (value, errors, warnings) for each property
  const {
    rootFolderPath,
    monitor,
    monitorUpdates,
    qualityProfileId,
    minimumAvailability,
    searchForGame,
    platform,
    tags,
  } = settings;

  const handleInputChange = useCallback(
    ({ name, value }: InputChanged) => {
      dispatch(setAddGameDefault({ [name]: value }));
    },
    [dispatch]
  );

  const handleAddGamePress = useCallback(() => {
    dispatch(
      addGame({
        igdbId,
        steamAppId,
        rawgId,
        rootFolderPath: rootFolderPath.value,
        monitor: monitor.value,
        monitorUpdates: monitorUpdates.value,
        qualityProfileId: qualityProfileId.value,
        minimumAvailability: minimumAvailability.value,
        searchForGame: searchForGame.value,
        platform: platform.value,
        tags: tags.value,
      })
    );
  }, [
    dispatch,
    igdbId,
    steamAppId,
    rawgId,
    rootFolderPath,
    monitor,
    monitorUpdates,
    qualityProfileId,
    minimumAvailability,
    searchForGame,
    platform,
    tags,
  ]);

  return (
    <AddNewGameModalContent
      title={title}
      year={year || 0}
      overview={overview}
      images={images || []}
      isAdding={isAdding}
      addErrorMessages={addErrorMessages}
      isSmallScreen={isSmallScreen}
      isWindows={isWindows}
      rootFolderPath={rootFolderPath}
      monitor={monitor}
      monitorUpdates={monitorUpdates}
      qualityProfileId={qualityProfileId}
      minimumAvailability={minimumAvailability}
      searchForGame={searchForGame}
      platform={platform}
      tags={tags}
      folder={folder}
      onModalClose={onModalClose}
      onInputChange={handleInputChange}
      onAddGamePress={handleAddGamePress}
    />
  );
}

export default AddNewDiscoverGameModalContentConnector;
