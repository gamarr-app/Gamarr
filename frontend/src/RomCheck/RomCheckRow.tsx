import Label from 'Components/Label';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableRow from 'Components/Table/TableRow';
import GameTitleLink from 'Game/GameTitleLink';
import useGame from 'Game/useGame';
import { RomCheckResult } from './RomCheckReport';
import { getRomCheckDetails, getRomCheckStatus } from './romCheckStatuses';
import styles from './RomCheckRow.css';

function RomCheckRow(result: RomCheckResult) {
  const { gameId, relativePath, status } = result;
  const game = useGame(gameId);
  const { label, kind } = getRomCheckStatus(status);

  return (
    <TableRow>
      <TableRowCell className={styles.status}>
        <Label kind={kind}>{label()}</Label>
      </TableRowCell>

      <TableRowCell>
        {game ? (
          <GameTitleLink titleSlug={game.titleSlug} title={game.title} />
        ) : null}
      </TableRowCell>

      <TableRowCell className={styles.path}>{relativePath}</TableRowCell>

      <TableRowCell className={styles.details}>
        {getRomCheckDetails(result)}
      </TableRowCell>
    </TableRow>
  );
}

export default RomCheckRow;
