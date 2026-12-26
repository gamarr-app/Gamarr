import TableRowCell from 'Components/Table/Cells/TableRowCell';
import translate from 'Utilities/String/translate';

interface GameFilePathCellProps {
  className: string;
  relativePath: string;
  path?: string;
  sceneName?: string;
}

// An empty relativePath means a folder-based GameFile, which is named after
// its release, or failing that its folder.
function GameFilePathCell({
  className,
  relativePath,
  path,
  sceneName,
}: GameFilePathCellProps) {
  const displayPath =
    relativePath ||
    sceneName ||
    path?.split(/[/\\]/).filter(Boolean).pop() ||
    translate('GameFolder');

  return (
    <TableRowCell
      className={className}
      title={
        relativePath || path || sceneName || translate('GameFolderTooltip')
      }
    >
      {displayPath}
    </TableRowCell>
  );
}

export default GameFilePathCell;
