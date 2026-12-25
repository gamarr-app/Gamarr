import Label from 'Components/Label';
import Link from 'Components/Link/Link';
import { GameCompatibility } from 'Game/Game';
import { kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';

const steamDeckRatings = {
  unsupported: { kind: kinds.DANGER, name: 'Unsupported' },
  playable: { kind: kinds.WARNING, name: 'Playable' },
  verified: { kind: kinds.SUCCESS, name: 'Verified' },
} as const;

const protonDbRatings = {
  borked: { kind: kinds.DANGER, name: 'Borked' },
  bronze: { kind: kinds.WARNING, name: 'Bronze' },
  silver: { kind: kinds.WARNING, name: 'Silver' },
  gold: { kind: kinds.SUCCESS, name: 'Gold' },
  platinum: { kind: kinds.SUCCESS, name: 'Platinum' },
  native: { kind: kinds.SUCCESS, name: 'Native' },
} as const;

interface GameCompatibilityLabelsProps {
  compatibility: GameCompatibility;
  steamAppId: number;
}

function GameCompatibilityLabels(props: GameCompatibilityLabelsProps) {
  const { compatibility, steamAppId } = props;
  const { steamDeck, protonDb } = compatibility;

  const deckRating =
    steamDeck === 'unknown' ? null : steamDeckRatings[steamDeck];
  const protonRating = protonDb === 'none' ? null : protonDbRatings[protonDb];

  return (
    <>
      {deckRating ? (
        <Label kind={deckRating.kind} size={sizes.LARGE}>
          {translate('SteamDeckRating', {
            rating: translate(deckRating.name),
          })}
        </Label>
      ) : null}

      {protonRating ? (
        // Ratings stored before they named their app belong to the entry's own
        <Link
          to={`https://www.protondb.com/app/${compatibility.steamAppId || steamAppId}`}
        >
          <Label kind={protonRating.kind} size={sizes.LARGE}>
            {translate('ProtonDbRating', {
              rating: translate(protonRating.name),
            })}
          </Label>
        </Link>
      ) : null}
    </>
  );
}

export default GameCompatibilityLabels;
