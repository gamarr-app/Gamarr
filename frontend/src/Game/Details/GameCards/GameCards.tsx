import { ReactNode } from 'react';
import { Link } from 'react-router';
import FieldSet from 'Components/FieldSet';
import Icon from 'Components/Icon';
import Game, { Image } from 'Game/Game';
import GamePoster from 'Game/GamePoster';
import { icons } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './GameCards.css';

interface GameCardSectionProps {
  legend: string;
  children: ReactNode;
}

export function GameCardSection({ legend, children }: GameCardSectionProps) {
  return (
    <FieldSet legend={legend}>
      <div className={styles.container}>{children}</div>
    </FieldSet>
  );
}

export function GameCardGrid({ children }: { children: ReactNode }) {
  return <div className={styles.grid}>{children}</div>;
}

interface GameCardProps {
  to: string;
  images: Image[];
  title: string;
  subtitle?: ReactNode;
  children: ReactNode;
}

export function GameCard({
  to,
  images,
  title,
  subtitle,
  children,
}: GameCardProps) {
  return (
    <Link className={styles.card} to={to}>
      <GamePoster className={styles.poster} images={images} size={250} />
      <div className={styles.info}>
        <h4 className={styles.title}>{title}</h4>
        {subtitle ? <span className={styles.subtitle}>{subtitle}</span> : null}
        <div className={styles.status}>{children}</div>
      </div>
    </Link>
  );
}

interface LibraryGameCardProps {
  game: Game;
  subtitle?: ReactNode;
}

export function LibraryGameCard({ game, subtitle }: LibraryGameCardProps) {
  return (
    <GameCard
      to={`/game/${game.titleSlug}`}
      images={game.images}
      title={game.title}
      subtitle={subtitle}
    >
      <Icon
        name={game.monitored ? icons.MONITORED : icons.UNMONITORED}
        className={
          game.monitored ? styles.monitoredIcon : styles.unmonitoredIcon
        }
        title={
          game.monitored ? translate('Monitored') : translate('Unmonitored')
        }
      />
      <Icon
        name={game.hasFile ? icons.CHECK : icons.MISSING}
        className={game.hasFile ? styles.hasFile : styles.noFile}
        title={game.hasFile ? translate('Downloaded') : translate('Missing')}
      />
    </GameCard>
  );
}
