import { useCallback, useEffect, useMemo, useRef } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { createSelector } from 'reselect';
import { Error } from 'App/State/AppSectionState';
import { GamePlatform, Image } from 'Game/Game';
import platformOptions, {
  getUnambiguousPlatform,
  isPlatformed,
} from 'Game/platformOptions';
import usePrevious from 'Helpers/Hooks/usePrevious';
import {
  addGame,
  AddGameState,
  setAddGameDefault,
} from 'Store/Actions/addGameActions';
import { set } from 'Store/Actions/baseActions';
import {
  fetchPlatformRootFolders,
  PlatformRootFolderItem,
} from 'Store/Actions/settingsActions';
import createAllGamesSelector from 'Store/Selectors/createAllGamesSelector';
import createDimensionsSelector from 'Store/Selectors/createDimensionsSelector';
import createSystemStatusSelector from 'Store/Selectors/createSystemStatusSelector';
import selectSettings from 'Store/Selectors/selectSettings';
import { InputChanged } from 'typings/inputs';
import { Failure } from 'typings/pending';
import getAddGameErrorMessages from 'Utilities/Game/getAddGameErrorMessages';
import { getUncoveredPlatforms } from 'Utilities/Game/isExistingGame';
import AddNewGameModalContent from './AddNewGameModalContent';

interface FormValue<T> {
  value: T;
  errors?: Failure[];
  warnings?: Failure[];
}

interface AddGameAppState {
  addGame: AddGameState;
}

const addNewGameModalContentSelector = createSelector(
  (state: AddGameAppState) => state.addGame,
  createDimensionsSelector(),
  createSystemStatusSelector(),
  (addGameState, dimensions, systemStatus) => {
    const { isAdding, addError, defaults } = addGameState;

    const { settings, validationErrors } = selectSettings(
      defaults,
      {},
      addError as Error | undefined
    );

    return {
      isAdding,
      addError: addError as Error | undefined,
      addErrorMessages: getAddGameErrorMessages(addError, validationErrors),
      isSmallScreen: dimensions.isSmallScreen,
      isWindows: systemStatus.isWindows,
      ...settings,
    };
  }
);

interface AddNewGameModalContentConnectorProps {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  title: string;
  year: number;
  overview?: string;
  folder: string;
  images: Image[];
  platforms?: GamePlatform[];
  onModalClose: () => void;
}

function AddNewGameModalContentConnector(
  props: AddNewGameModalContentConnectorProps
) {
  const {
    igdbId,
    steamAppId,
    rawgId,
    title,
    year,
    overview,
    folder,
    images,
    platforms,
    onModalClose,
  } = props;

  const dispatch = useDispatch();

  const {
    isAdding,
    addError,
    addErrorMessages,
    isSmallScreen,
    isWindows,
    rootFolderPath,
    monitor,
    monitorUpdates,
    qualityProfileId,
    minimumAvailability,
    searchForGame,
    tags,
    platform,
  } = useSelector(addNewGameModalContentSelector) as {
    isAdding: boolean;
    addError?: Error;
    addErrorMessages: string[];
    isSmallScreen: boolean;
    isWindows: boolean;
    rootFolderPath?: FormValue<string>;
    monitor: FormValue<string>;
    monitorUpdates: FormValue<boolean>;
    qualityProfileId?: FormValue<number>;
    minimumAvailability: FormValue<string>;
    searchForGame: FormValue<boolean>;
    tags: FormValue<number[]>;
    platform?: FormValue<string>;
  };

  const platformRootFolders = useSelector(
    (state: {
      settings: {
        platformRootFolders: {
          isPopulated: boolean;
          items: PlatformRootFolderItem[];
        };
      };
    }) => state.settings.platformRootFolders
  );

  useEffect(() => {
    dispatch(fetchPlatformRootFolders());
  }, [dispatch]);

  // The error of an earlier failed add belongs to that game, not this one.
  useEffect(() => {
    dispatch(set({ section: 'addGame', addError: null }));
  }, [dispatch]);

  // A title already in the library for some of its platforms can only be added
  // for the others (the same title is allowed once per platform), so offer just
  // those and move the selection onto the first one. Otherwise the dialog
  // would open on "Any", which collides with every existing row.
  const allGames = useSelector(createAllGamesSelector());
  const uncoveredPlatforms = useMemo(
    () =>
      getUncoveredPlatforms(
        allGames,
        { igdbId, steamAppId, rawgId },
        platforms
      ),
    [allGames, igdbId, steamAppId, rawgId, platforms]
  );
  const availablePlatformOptions = useMemo(
    () =>
      uncoveredPlatforms?.length
        ? platformOptions.filter((o) => uncoveredPlatforms.includes(o.key))
        : platformOptions,
    [uncoveredPlatforms]
  );

  // The choices made for a partly added title are dictated by what is missing,
  // not a preference, so put the remembered defaults back afterwards.
  // A ref keeps only the values from the first render, before the dialog moves
  // the selection.
  const defaultsToRestoreRef = useRef(
    uncoveredPlatforms
      ? {
          platform: platform?.value ?? 'unknown',
          rootFolderPath: rootFolderPath?.value ?? '',
        }
      : null
  );

  useEffect(() => {
    const defaultsToRestore = defaultsToRestoreRef.current;

    return () => {
      if (defaultsToRestore) {
        dispatch(setAddGameDefault(defaultsToRestore));
      }
    };
  }, [dispatch]);

  // A title can stay addable for its other platforms after an add, so a
  // successful add closes the dialog rather than the title becoming existing.
  const wasAdding = usePrevious(isAdding);

  useEffect(() => {
    if (wasAdding && !isAdding && !addError) {
      onModalClose();
    }
  }, [wasAdding, isAdding, addError, onModalClose]);

  const selectedPlatform = platform?.value;
  const firstUncovered = uncoveredPlatforms?.[0];

  useEffect(() => {
    if (
      firstUncovered &&
      (!selectedPlatform || !uncoveredPlatforms?.includes(selectedPlatform))
    ) {
      dispatch(setAddGameDefault({ platform: firstUncovered }));
    }
  }, [dispatch, firstUncovered, selectedPlatform, uncoveredPlatforms]);

  // The root folder stays a per-add choice, this only pre-fills it: a Switch
  // exclusive lands on the Switch default instead of whatever was used last.
  // The platform the user picked wins over the one derived from metadata,
  // which is the same precedence AddGameService applies server side.
  const effectivePlatform =
    platform?.value && isPlatformed(platform.value)
      ? platform.value
      : getUnambiguousPlatform(platforms);

  // Applied once per platform so that changing the root folder by hand
  // afterwards sticks (and so a default pointing at a removed root folder
  // can't ping-pong with RootFolderSelectInput's own fallback).
  const appliedPlatformRef = useRef<string | null>(null);

  useEffect(() => {
    if (!platformRootFolders.isPopulated) {
      return;
    }

    if (appliedPlatformRef.current === effectivePlatform) {
      return;
    }

    appliedPlatformRef.current = effectivePlatform;

    const defaultRootFolder =
      platformRootFolders.items.find((i) => i.platform === effectivePlatform) ??
      platformRootFolders.items.find((i) => i.platform === 'unknown');

    if (defaultRootFolder) {
      dispatch(setAddGameDefault({ rootFolderPath: defaultRootFolder.path }));
    }
  }, [dispatch, effectivePlatform, platformRootFolders]);

  const onInputChange = useCallback(
    ({ name, value }: InputChanged) => {
      dispatch(setAddGameDefault({ [name]: value }));
    },
    [dispatch]
  );

  const onAddGamePress = useCallback(() => {
    dispatch(
      addGame({
        igdbId,
        steamAppId,
        rawgId,
        rootFolderPath: rootFolderPath?.value || '',
        monitor: monitor.value,
        monitorUpdates: monitorUpdates.value,
        qualityProfileId: qualityProfileId?.value || 0,
        minimumAvailability: minimumAvailability.value,
        searchForGame: searchForGame.value,
        tags: tags.value,
        platform: platform?.value ?? 'unknown',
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
    tags,
    platform,
  ]);

  return (
    <AddNewGameModalContent
      title={title}
      year={year}
      overview={overview}
      images={images}
      isAdding={isAdding}
      addError={addError}
      addErrorMessages={addErrorMessages}
      rootFolderPath={rootFolderPath}
      monitor={monitor}
      monitorUpdates={monitorUpdates}
      qualityProfileId={qualityProfileId}
      minimumAvailability={minimumAvailability}
      searchForGame={searchForGame}
      platform={platform}
      platformOptions={availablePlatformOptions}
      folder={folder}
      tags={tags}
      isSmallScreen={isSmallScreen}
      isWindows={isWindows}
      onModalClose={onModalClose}
      onInputChange={onInputChange}
      onAddGamePress={onAddGamePress}
    />
  );
}

export default AddNewGameModalContentConnector;
