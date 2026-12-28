import { useMemo } from 'react';
import InteractiveImport from 'InteractiveImport/InteractiveImport';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import styles from './DeleteGameFilesMessage.css';

interface DeleteGameFilesMessageProps {
  items: InteractiveImport[];
  selectedIds: number[];
}

// The confirmation says how many of the selected rows are library files, and
// how much deleting them frees.
function DeleteGameFilesMessage({
  items,
  selectedIds,
}: DeleteGameFilesMessageProps) {
  const { totalDeleteGameFileCount, totalDeleteGameFileSize } = useMemo(() => {
    return items.reduce(
      (acc, item) => {
        if (selectedIds.indexOf(item.id) > -1 && item.gameFileId) {
          acc.totalDeleteGameFileCount++;
          acc.totalDeleteGameFileSize += item.size;
        }

        return acc;
      },
      {
        totalDeleteGameFileCount: 0,
        totalDeleteGameFileSize: 0,
      }
    );
  }, [items, selectedIds]);

  return (
    <>
      <div>{translate('DeleteSelectedGameFilesHelpText')}</div>

      <div className={styles.deleteFilesMessage}>
        {translate('DeleteSelectedGameFilesCount', {
          gameFileCount: totalDeleteGameFileCount,
          size: formatBytes(totalDeleteGameFileSize),
        })}
      </div>
    </>
  );
}

export default DeleteGameFilesMessage;
