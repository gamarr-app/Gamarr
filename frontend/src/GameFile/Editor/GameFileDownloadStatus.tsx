import ProgressBar from 'Components/ProgressBar';
import { kinds } from 'Helpers/Props';
import Queue from 'typings/Queue';
import translate from 'Utilities/String/translate';
import styles from './GameFileDownloadStatus.css';

interface GameFileDownloadStatusProps {
  queueItem: Queue;
  hasFiles: boolean;
}

// A grab in flight is the usual reason the file table is empty, so say so here
// rather than floating a bare icon above it.
function GameFileDownloadStatus({
  queueItem,
  hasFiles,
}: GameFileDownloadStatusProps) {
  const { title, size, sizeLeft } = queueItem;
  const progress = size ? 100 - (sizeLeft / size) * 100 : 0;

  return (
    <div className={styles.downloading}>
      <div className={styles.downloadingTitle}>
        {hasFiles
          ? translate('DownloadingRelease', { title })
          : translate('NoGameFilesDownloading', { title })}
      </div>

      <ProgressBar
        progress={progress}
        kind={kinds.PURPLE}
        showText={true}
        width={150}
        title={title}
      />
    </div>
  );
}

export default GameFileDownloadStatus;
