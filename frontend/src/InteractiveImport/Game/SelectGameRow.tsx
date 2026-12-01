import Label from 'Components/Label';
import VirtualTableRowCell from 'Components/Table/Cells/VirtualTableRowCell';
import platformLabel from 'Game/platformLabel';
import styles from './SelectGameRow.css';

interface SelectGameRowProps {
  title: string;
  igdbId: number;
  steamAppId: number;
  year: number;
  platform?: string;
}

function SelectGameRow({
  title,
  year,
  platform,
  igdbId,
  steamAppId,
}: SelectGameRowProps) {
  return (
    <>
      <VirtualTableRowCell className={styles.title}>
        {title}
      </VirtualTableRowCell>

      <VirtualTableRowCell className={styles.year}>{year}</VirtualTableRowCell>

      <VirtualTableRowCell className={styles.platform}>
        {platformLabel(platform)}
      </VirtualTableRowCell>

      <VirtualTableRowCell className={styles.steamAppId}>
        {steamAppId ? <Label>{steamAppId}</Label> : null}
      </VirtualTableRowCell>

      <VirtualTableRowCell className={styles.igdbId}>
        <Label>{igdbId}</Label>
      </VirtualTableRowCell>
    </>
  );
}

export default SelectGameRow;
