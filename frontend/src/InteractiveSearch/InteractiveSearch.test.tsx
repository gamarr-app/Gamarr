import { render } from '@testing-library/react';
import { fetchReleases } from 'Store/Actions/releaseActions';
import InteractiveSearch from './InteractiveSearch';

const mockReleases = {
  isFetching: false,
  isPopulated: false,
  error: null as object | null,
  items: [],
  totalItems: 0,
};

// Stable, as the store's dispatch is: it is an effect dependency.
const mockDispatch = jest.fn();

jest.mock('react-redux', () => ({
  useDispatch: () => mockDispatch,
  useSelector: () => mockReleases,
}));

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

jest.mock('Store/Actions/releaseActions', () => ({
  fetchReleases: jest.fn(),
  grabRelease: jest.fn(),
  setReleasesFilter: jest.fn(),
  setReleasesSort: jest.fn(),
}));

jest.mock('Store/Actions/gameBlocklistActions', () => ({
  fetchGameBlocklist: jest.fn(),
}));

jest.mock('Store/Actions/gameHistoryActions', () => ({
  fetchGameHistory: jest.fn(),
}));

jest.mock('Store/Selectors/createClientSideCollectionSelector', () => ({
  __esModule: true,
  default: () => () => ({}),
}));

jest.mock('Components/Alert', () => () => null);
jest.mock('Components/Icon', () => () => null);
jest.mock('Components/Loading/LoadingIndicator', () => () => null);
jest.mock('Components/Menu/FilterMenu', () => () => null);
jest.mock('Components/Menu/PageMenuButton', () => () => null);
jest.mock('Components/Table/Table', () => () => null);
jest.mock('Components/Table/TableBody', () => () => null);
jest.mock('./InteractiveSearchFilterModal', () => () => null);
jest.mock('./InteractiveSearchRow', () => () => null);

describe('InteractiveSearch', () => {
  it('should not search again after the search fails', () => {
    const { rerender } = render(
      <InteractiveSearch searchPayload={{ gameId: 1 }} />
    );

    mockReleases.isFetching = true;
    rerender(<InteractiveSearch searchPayload={{ gameId: 1 }} />);

    mockReleases.isFetching = false;
    mockReleases.error = { status: 500 };
    rerender(<InteractiveSearch searchPayload={{ gameId: 1 }} />);

    expect(fetchReleases).toHaveBeenCalledTimes(1);
  });
});
