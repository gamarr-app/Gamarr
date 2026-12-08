import { ComponentType } from 'react';
import { connect, ConnectedProps } from 'react-redux';
import { createSelector } from 'reselect';

interface DiscoverGame {
  id: number;
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  title: string;
  sortTitle: string;
  year?: number;
  studio?: string;
  status: string;
  overview?: string;
  images?: Array<{ coverType: string; url: string }>;
  genres: string[];
  ratings?: {
    igdb?: { value: number };
    metacritic?: { value: number };
  };
  certification?: string;
  physicalRelease?: string;
  digitalRelease?: string;
  runtime?: number;
  isExcluded: boolean;
  isExisting: boolean;
  lists: unknown[];
}

interface DiscoverGameState {
  items: DiscoverGame[];
}

interface RootState {
  discoverGame: DiscoverGameState;
}

export interface DiscoverGameProps {
  id: number;
  isSelected?: boolean;
  onSelectedChange?: (options: {
    id: number | string;
    value: boolean | null;
    shiftKey: boolean;
  }) => void;
  [key: string]: unknown;
}

// `id` is the row id (see getGameRowId): igdbId is 0 for every Steam-only and
// RAWG-only game, so it can't be used to find the row.
interface OwnProps {
  id: number;
  // eslint-disable-next-line @typescript-eslint/no-explicit-any -- Component receives merged props from Redux and parent
  component: ComponentType<any>;
  isSelected?: boolean;
  onSelectedChange?: (options: {
    id: number | string;
    value: boolean | null;
    shiftKey: boolean;
  }) => void;
  [key: string]: unknown;
}

// StateProps matches the shape returned by mapStateToProps. The id comes from
// the parent: it is always set there, even when no game is found.
interface StateProps extends Partial<Omit<DiscoverGame, 'id'>> {
  hasGame: boolean;
}

function createMapStateToProps() {
  return createSelector(
    (_state: RootState, { id }: OwnProps) => id,
    (state: RootState) => state.discoverGame,
    (id, discoverGame): StateProps => {
      const game = discoverGame.items.find((g) => g.id === id);

      // If a game is deleted this selector may fire before the parent
      // selectors, which will result in an undefined game, if that happens
      // we want to return early here and again in the render function to avoid
      // trying to show a game that has no information available.

      if (!game) {
        return { hasGame: false };
      }

      return {
        ...game,
        hasGame: true,
      };
    }
  );
}

const connector = connect(createMapStateToProps);

type PropsFromRedux = ConnectedProps<typeof connector>;

function DiscoverGameItemConnectorWrapper(props: OwnProps & PropsFromRedux) {
  const { hasGame, component: ItemComponent, ...otherProps } = props;

  if (!hasGame) {
    return null;
  }

  return <ItemComponent {...otherProps} />;
}

export default connector(
  DiscoverGameItemConnectorWrapper
) as ComponentType<OwnProps>;
