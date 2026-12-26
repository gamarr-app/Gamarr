import InfoLabel from 'Components/InfoLabel';
import Game, { GamePlatform } from 'Game/Game';
import { sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './GameDetails.css';

interface GameMetadataInfoLabelsProps {
  game: Game;
}

// The header labels for the game metadata that Radarr has no equivalent of.
function GameMetadataInfoLabels({ game }: GameMetadataInfoLabelsProps) {
  const {
    studio,
    developer,
    publisher,
    gameEngine,
    gameModes = [],
    themes = [],
    platforms = [],
  } = game;

  return (
    <>
      {developer && developer !== studio ? (
        <InfoLabel
          className={styles.detailsInfoLabel}
          name={translate('Developer')}
          size={sizes.LARGE}
        >
          <span className={styles.studio}>{developer}</span>
        </InfoLabel>
      ) : null}

      {publisher ? (
        <InfoLabel
          className={styles.detailsInfoLabel}
          name={translate('Publisher')}
          size={sizes.LARGE}
        >
          <span className={styles.studio}>{publisher}</span>
        </InfoLabel>
      ) : null}

      {gameEngine ? (
        <InfoLabel
          className={styles.detailsInfoLabel}
          name={translate('GameEngine')}
          size={sizes.LARGE}
        >
          <span className={styles.studio}>{gameEngine}</span>
        </InfoLabel>
      ) : null}

      {gameModes.length > 0 ? (
        <InfoLabel
          className={styles.detailsInfoLabel}
          name={translate('GameModes')}
          size={sizes.LARGE}
        >
          <span className={styles.studio}>{gameModes.join(', ')}</span>
        </InfoLabel>
      ) : null}

      {platforms.length > 0 ? (
        <InfoLabel
          className={styles.detailsInfoLabel}
          name={translate('Platforms')}
          size={sizes.LARGE}
        >
          <span className={styles.studio}>
            {platforms
              .map((p: GamePlatform) => p.abbreviation || p.name)
              .join(', ')}
          </span>
        </InfoLabel>
      ) : null}

      {themes.length > 0 ? (
        <InfoLabel
          className={styles.detailsInfoLabel}
          name={translate('Themes')}
          size={sizes.LARGE}
        >
          <span className={styles.studio}>{themes.join(', ')}</span>
        </InfoLabel>
      ) : null}
    </>
  );
}

export default GameMetadataInfoLabels;
