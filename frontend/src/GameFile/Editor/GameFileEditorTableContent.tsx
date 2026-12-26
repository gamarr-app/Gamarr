import { useMemo } from 'react';
import { useSelector } from 'react-redux';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import { GameFile } from 'GameFile/GameFile';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { createQueueItemSelectorForHook } from 'Store/Selectors/createQueueItemSelector';
import { TableOptionsChangePayload } from 'typings/Table';
import translate from 'Utilities/String/translate';
import GameFileDownloadStatus from './GameFileDownloadStatus';
import GameFileEditorRow from './GameFileEditorRow';
import styles from './GameFileEditorTableContent.css';

interface GameFileEditorTableContentProps {
  gameId?: number;
  isDeleting: boolean;
  items: GameFile[];
  columns: Column[];
  sortKey: string;
  sortDirection: SortDirection;
  onTableOptionChange: (payload: TableOptionsChangePayload) => void;
  onSortPress: (name: string, sortDirection?: SortDirection) => void;
  onDeletePress: (id: number) => void;
}

function GameFileEditorTableContent(props: GameFileEditorTableContentProps) {
  const {
    gameId,
    items,
    columns,
    sortKey,
    sortDirection,
    onSortPress,
    onTableOptionChange,
    onDeletePress,
  } = props;

  const queueItem = useSelector(
    useMemo(() => createQueueItemSelectorForHook(gameId ?? 0), [gameId])
  );

  return (
    <div>
      {queueItem ? (
        <GameFileDownloadStatus
          queueItem={queueItem}
          hasFiles={!!items.length}
        />
      ) : null}

      {!items.length && !queueItem && (
        <div className={styles.blankpad}>
          {translate('NoGameFilesToManage')}
        </div>
      )}

      {!!items.length && (
        <Table
          columns={columns}
          sortKey={sortKey}
          sortDirection={sortDirection}
          onSortPress={onSortPress}
          onTableOptionChange={onTableOptionChange}
        >
          <TableBody>
            {items.map((item) => {
              return (
                <GameFileEditorRow
                  key={item.id}
                  columns={columns}
                  {...item}
                  onDeleteGameFile={onDeletePress}
                />
              );
            })}
          </TableBody>
        </Table>
      )}
    </div>
  );
}

export default GameFileEditorTableContent;
