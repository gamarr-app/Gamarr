import { useCallback, useMemo, useRef, useState } from 'react';
import { useSelector } from 'react-redux';
import { List, ListImperativeAPI, RowComponentProps } from 'react-window';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import Scroller from 'Components/Scroller/Scroller';
import Column from 'Components/Table/Column';
import VirtualTableRowButton from 'Components/Table/VirtualTableRowButton';
import Game from 'Game/Game';
import platformLabel from 'Game/platformLabel';
import useVirtualScrollerSync from 'Helpers/Hooks/useVirtualScrollerSync';
import { scrollDirections } from 'Helpers/Props';
import createAllGamesSelector from 'Store/Selectors/createAllGamesSelector';
import { InputChanged } from 'typings/inputs';
import sortByProp from 'Utilities/Array/sortByProp';
import translate from 'Utilities/String/translate';
import SelectGameModalTableHeader from './SelectGameModalTableHeader';
import SelectGameRow from './SelectGameRow';
import styles from './SelectGameModalContent.css';

const columns = [
  {
    name: 'title',
    label: () => translate('Title'),
    isVisible: true,
  },
  {
    name: 'year',
    label: () => translate('Year'),
    isVisible: true,
  },
  {
    name: 'platform',
    label: () => translate('Platform'),
    isVisible: true,
  },
  {
    name: 'steamAppId',
    label: () => translate('SteamAppId'),
    isVisible: true,
  },
  {
    name: 'igdbId',
    label: () => translate('IGDBId'),
    isVisible: true,
  },
];

interface SelectGameModalContentProps {
  modalTitle: string;
  onGameSelect(game: Game): void;
  onModalClose(): void;
}

interface RowItemData {
  items: Game[];
  columns: Column[];
  onGameSelect(gameId: number): void;
}

function Row({
  index,
  style,
  items,
  onGameSelect,
}: RowComponentProps<RowItemData>) {
  const game = index >= items.length ? null : items[index];

  const handlePress = useCallback(() => {
    if (game?.id) {
      onGameSelect(game.id);
    }
  }, [game?.id, onGameSelect]);

  if (game == null) {
    return null;
  }

  return (
    <VirtualTableRowButton
      style={{
        display: 'flex',
        justifyContent: 'space-between',
        ...style,
      }}
      onPress={handlePress}
    >
      <SelectGameRow
        key={game.id}
        title={game.title}
        igdbId={game.igdbId}
        steamAppId={game.steamAppId}
        year={game.year}
        platform={game.platform}
      />
    </VirtualTableRowButton>
  );
}

function SelectGameModalContent(props: SelectGameModalContentProps) {
  const { modalTitle, onGameSelect, onModalClose } = props;

  const listRef = useRef<ListImperativeAPI>(null);
  const scrollerRef = useRef<HTMLDivElement>(null);
  const allGames: Game[] = useSelector(
    useMemo(() => createAllGamesSelector(), [])
  );
  const [filter, setFilter] = useState('');

  useVirtualScrollerSync({ scrollerRef, virtualizedRef: listRef });

  const onFilterChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setFilter(value);
    },
    [setFilter]
  );

  const onGameSelectWrapper = useCallback(
    (gameId: number) => {
      const game = allGames.find((s) => s.id === gameId) as Game;

      onGameSelect(game);
    },
    [allGames, onGameSelect]
  );

  const sortedGames = useMemo(
    () => [...allGames].sort(sortByProp('sortTitle')),
    [allGames]
  );

  const items = useMemo(
    () =>
      sortedGames.filter(
        (item) =>
          item.title.toLowerCase().includes(filter.toLowerCase()) ||
          platformLabel(item.platform)
            .toLowerCase()
            .includes(filter.toLowerCase()) ||
          item.igdbId.toString().includes(filter) ||
          item.steamAppId.toString().includes(filter)
      ),
    [sortedGames, filter]
  );

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {translate('SelectGameModalTitle', { modalTitle })}
      </ModalHeader>

      <ModalBody
        className={styles.modalBody}
        scrollDirection={scrollDirections.NONE}
      >
        <TextInput
          className={styles.filterInput}
          placeholder={translate('FilterGamePlaceholder')}
          name="filter"
          value={filter}
          autoFocus={true}
          onChange={onFilterChange}
        />

        <Scroller
          ref={scrollerRef}
          className={styles.scroller}
          autoFocus={false}
        >
          <SelectGameModalTableHeader columns={columns} />
          <List<RowItemData>
            listRef={listRef}
            style={{
              width: '100%',
              height: '100%',
              overflow: 'none',
            }}
            rowCount={items.length}
            rowHeight={38}
            rowProps={{
              items,
              columns,
              onGameSelect: onGameSelectWrapper,
            }}
            rowComponent={Row}
          />
        </Scroller>
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Cancel')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

export default SelectGameModalContent;
