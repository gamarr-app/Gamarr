import { useCallback, useMemo } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { Link } from 'react-router';
import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import IconButton from 'Components/Link/IconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import useGame from 'Game/useGame';
import { icons } from 'Helpers/Props';
import { toggleGameMonitored } from 'Store/Actions/gameActions';
import translate from 'Utilities/String/translate';
import {
  GameCardGrid,
  GameCardSection,
  LibraryGameCard,
} from '../GameCards/GameCards';
import styles from './DlcList.css';

function createDlcsSelector(parentIgdbId: number) {
  return createSelector(
    (state: AppState) => state.games,
    (games) => {
      const { items, isFetching, isPopulated } = games;

      // Find all games that have this game as their parent
      const dlcs = items.filter(
        (game) => game.parentGameIgdbId === parentIgdbId
      );

      return {
        dlcs,
        isFetching,
        isPopulated,
      };
    }
  );
}

function createParentGameSelector(parentIgdbId: number | undefined) {
  return createSelector(
    (state: AppState) => state.games,
    (games) => {
      if (!parentIgdbId) {
        return null;
      }

      const { items } = games;
      return items.find((game) => game.igdbId === parentIgdbId) ?? null;
    }
  );
}

interface DlcListProps {
  gameId: number;
}

function DlcList({ gameId }: DlcListProps) {
  const dispatch = useDispatch();
  const game = useGame(gameId);

  const igdbId = game?.igdbId ?? 0;
  const igdbDlcIds = game?.igdbDlcIds ?? [];
  const steamDlcIds = game?.steamDlcIds ?? [];
  const dlcReferences = game?.dlcReferences ?? [];
  const dlcCount = game?.dlcCount ?? 0;
  const isDlc = game?.isDlc ?? false;
  const parentGameIgdbId = game?.parentGameIgdbId;

  const { dlcs, isFetching, isPopulated } = useSelector(
    useMemo(() => createDlcsSelector(igdbId), [igdbId])
  );

  const parentGame = useSelector(
    useMemo(
      () => createParentGameSelector(parentGameIgdbId),
      [parentGameIgdbId]
    )
  );

  const handleMonitorAll = useCallback(() => {
    dlcs.forEach((dlc) => {
      if (!dlc.monitored) {
        dispatch(toggleGameMonitored({ gameId: dlc.id, monitored: true }));
      }
    });
  }, [dlcs, dispatch]);

  const handleUnmonitorAll = useCallback(() => {
    dlcs.forEach((dlc) => {
      if (dlc.monitored) {
        dispatch(toggleGameMonitored({ gameId: dlc.id, monitored: false }));
      }
    });
  }, [dlcs, dispatch]);

  // This game is a DLC - show parent game
  if (isDlc || parentGameIgdbId) {
    if (!parentGame) {
      // Parent not in library
      if (parentGameIgdbId) {
        return (
          <GameCardSection legend={translate('ParentGame')}>
            <div className={styles.blankpad}>
              {translate('ParentGameNotInLibrary')}
            </div>
          </GameCardSection>
        );
      }
      return null;
    }

    // Show parent game in same card style as DLCs
    return (
      <GameCardSection legend={translate('ParentGame')}>
        <GameCardGrid>
          <LibraryGameCard game={parentGame} />
        </GameCardGrid>
      </GameCardSection>
    );
  }

  if (isFetching) {
    return (
      <GameCardSection legend={translate('DlcAndExpansions')}>
        <LoadingIndicator />
      </GameCardSection>
    );
  }

  // If there are no DLCs listed and no DLC IDs, don't show anything
  if (!dlcs.length && !igdbDlcIds.length && !steamDlcIds.length) {
    return null;
  }

  // Show DLCs that are in the library
  if (dlcs.length > 0) {
    return (
      <GameCardSection legend={translate('DlcAndExpansions')}>
        <div className={styles.dlcToolbar}>
          <IconButton
            name={icons.MONITORED}
            title={translate('MonitorAll')}
            onPress={handleMonitorAll}
          />
          <IconButton
            name={icons.UNMONITORED}
            title={translate('UnmonitorAll')}
            onPress={handleUnmonitorAll}
          />
        </div>
        <GameCardGrid>
          {dlcs.map((dlc) => (
            <LibraryGameCard
              key={dlc.id}
              game={dlc}
              subtitle={dlc.gameTypeDisplayName}
            />
          ))}
        </GameCardGrid>
      </GameCardSection>
    );
  }

  // Show info about known DLCs not in the library
  if (dlcCount > 0 && isPopulated) {
    // Get the first DLC reference with a name, if available
    const firstDlcRef = dlcReferences.length > 0 ? dlcReferences[0] : null;

    // Use the appropriate field - prefer IGDB IDs, fall back to Steam
    const getSearchTerm = (): string => {
      if (igdbDlcIds.length > 0) {
        return `igdb:${igdbDlcIds.join(',')}`;
      }

      if (steamDlcIds.length > 0) {
        return `steam:${steamDlcIds.join(',')}`;
      }

      return game?.title ?? '';
    };

    const searchTerm = getSearchTerm();

    // Show DLC name if available and there's only one, otherwise show count
    const displayText =
      dlcCount === 1 && firstDlcRef?.name
        ? firstDlcRef.name
        : translate('DlcAvailableCount', { count: dlcCount });

    return (
      <GameCardSection legend={translate('DlcAndExpansions')}>
        <div className={styles.blankpad}>
          <Link
            className={styles.parentLink}
            to={`/add/new?term=${encodeURIComponent(searchTerm)}`}
          >
            {displayText}
          </Link>
        </div>
      </GameCardSection>
    );
  }

  return null;
}

export default DlcList;
