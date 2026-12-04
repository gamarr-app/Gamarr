import AppState from 'App/State/AppState';
import createCollectionClientSideCollectionItemsSelector from './createCollectionClientSideCollectionItemsSelector';
import createGameClientSideCollectionItemsSelector from './createGameClientSideCollectionItemsSelector';

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

const createState = (
  ui: Record<string, unknown> = {},
  item: Record<string, unknown> = {}
) => {
  const section = {
    items: [{ id: 1, sortTitle: 'portal', ...item }],
  };

  const uiSection = {
    sortKey: 'sortTitle',
    sortDirection: 'ascending',
    selectedFilterKey: 'all',
    filters: [{ key: 'all', label: 'All', filters: [] }],
    view: 'posters',
    ...ui,
  };

  return {
    games: section,
    gameCollections: section,
    gameIndex: uiSection,
    customFilters: { items: [] },
  } as unknown as AppState;
};

describe.each([
  ['games', createGameClientSideCollectionItemsSelector],
  ['collections', createCollectionClientSideCollectionItemsSelector],
])('%s collection items selector', (_name, createItemsSelector) => {
  it.each<[string, unknown]>([
    ['view', 'table'],
    ['sortKey', 'id'],
    ['columns', [{ name: 'year', isVisible: true }]],
  ])('should return a changed %s when the items are the same', (key, value) => {
    const selector = createItemsSelector('gameIndex');

    selector(createState());

    expect(selector(createState({ [key]: value }))).toHaveProperty(key, value);
  });

  it('should reuse the result when only a volatile game field changed', () => {
    const selector = createItemsSelector('gameIndex');
    const first = selector(createState({}, { hasFile: false }));

    expect(selector(createState({}, { hasFile: true }))).toBe(first);
  });
});
