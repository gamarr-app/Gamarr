import TableRowCell from 'Components/Table/Cells/TableRowCell';
import ComponentTypeLabel from 'Game/ComponentTypeLabel';
import { kinds } from 'Helpers/Props';
import styles from './GameFileComponentCell.css';

interface GameFileComponentCellProps {
  componentType: string;
  componentTitle?: string;
}

function GameFileComponentCell({
  componentType,
  componentTitle,
}: GameFileComponentCellProps) {
  if (!componentTitle) {
    return <TableRowCell>-</TableRowCell>;
  }

  return (
    <TableRowCell className={styles.component}>
      <div className={styles.componentContent}>
        <ComponentTypeLabel
          componentType={componentType}
          unknownKind={kinds.DEFAULT}
        />

        <span className={styles.componentTitle}>{componentTitle}</span>
      </div>
    </TableRowCell>
  );
}

export default GameFileComponentCell;
