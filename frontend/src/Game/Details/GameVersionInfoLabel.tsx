import { useSelector } from 'react-redux';
import AppState from 'App/State/AppState';
import InfoLabel from 'Components/InfoLabel';
import { sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './GameDetails.css';

interface GameVersionInfoLabelProps {
  gameFileId?: number;
}

// The version of the game's primary file, or of the first file listed when the
// game names none.
function GameVersionInfoLabel({ gameFileId }: GameVersionInfoLabelProps) {
  const version = useSelector((state: AppState) => {
    const { items } = state.gameFiles;
    const primaryFile = gameFileId
      ? items.find((f) => f.id === gameFileId)
      : items[0];

    return primaryFile?.version;
  });

  return version ? (
    <InfoLabel
      className={styles.detailsInfoLabel}
      name={translate('Version')}
      size={sizes.LARGE}
    >
      <span className={styles.version}>{version}</span>
    </InfoLabel>
  ) : null;
}

export default GameVersionInfoLabel;
