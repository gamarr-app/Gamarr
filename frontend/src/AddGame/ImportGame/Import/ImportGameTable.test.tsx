import { render } from '@testing-library/react';
import { ComponentProps, createRef } from 'react';
import ImportGameTable from './ImportGameTable';

jest.mock('Components/Table/VirtualTable', () => ({
  __esModule: true,
  default: () => <div />,
}));

jest.mock('Components/Table/VirtualTableRow', () => ({
  __esModule: true,
  default: () => <div />,
}));

jest.mock('./ImportGameHeader', () => ({
  __esModule: true,
  default: () => <div />,
}));

jest.mock('./ImportGameRowConnector', () => ({
  __esModule: true,
  default: () => <div />,
}));

const id = '/games/PC/Hades';
const selectedGame = { igdbId: 0, steamAppId: 1145360 };

type Item = ComponentProps<typeof ImportGameTable>['items'][number];

function getTicks(...steps: Item[]) {
  const onSelectedChange = jest.fn();
  const table = (item: Item) => (
    <ImportGameTable
      rootFolderId={1}
      items={[item]}
      unmappedFolders={[]}
      defaultMonitor="gameOnly"
      allSelected={false}
      allUnselected={false}
      selectedState={{}}
      isSmallScreen={false}
      allGames={[]}
      platformRootFolders={[]}
      scrollerRef={createRef<HTMLElement>()}
      onSelectAllChange={jest.fn()}
      onSelectedChange={onSelectedChange}
      onRemoveSelectedStateItem={jest.fn()}
      onGameLookup={jest.fn()}
      onSetImportGameValue={jest.fn()}
    />
  );

  const { rerender } = render(table({ id, path: id }));
  steps.forEach((item) => rerender(table(item)));

  return onSelectedChange.mock.calls.map(([change]) => change.value);
}

describe('ImportGameTable', () => {
  it('should tick a row with a certain match', () => {
    expect(
      getTicks({ id, path: id, selectedGame, isSuggestion: false })
    ).toEqual([true]);
  });

  it('should leave a suggestion unticked until the user picks it', () => {
    expect(
      getTicks(
        { id, path: id, selectedGame, isSuggestion: true },
        { id, path: id, selectedGame, isSuggestion: false }
      )
    ).toEqual([false, true]);
  });
});
