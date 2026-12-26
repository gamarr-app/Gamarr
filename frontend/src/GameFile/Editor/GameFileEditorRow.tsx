import { useCallback } from 'react';
import IconButton from 'Components/Link/IconButton';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import GameLanguages from 'Game/GameLanguages';
import FileEditModal from 'GameFile/Edit/FileEditModal';
import useModalOpenState from 'Helpers/Hooks/useModalOpenState';
import { icons, kinds } from 'Helpers/Props';
import Language from 'Language/Language';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import FileDetailsModal from '../FileDetailsModal';
import GameFileComponentCell from './GameFileComponentCell';
import GameFilePathCell from './GameFilePathCell';
import styles from './GameFileEditorRow.css';

interface GameFileEditorRowProps {
  id: number;
  path?: string;
  componentType: string;
  componentTitle?: string;
  size: number;
  relativePath: string;
  sceneName?: string;
  releaseGroup?: string;
  version?: string;
  languages?: Language[];
  dateAdded?: string;
  columns: Column[];
  onDeleteGameFile: (gameFileId: number) => void;
}

function GameFileEditorRow(props: GameFileEditorRowProps) {
  const {
    id,
    path,
    componentType,
    componentTitle,
    relativePath,
    size,
    sceneName,
    releaseGroup,
    version,
    languages = [],
    dateAdded,
    columns,
    onDeleteGameFile,
  } = props;

  const [
    isGameFileDetailsModalOpen,
    onGameFileDetailsModalPress,
    onGameFileDetailsModalClose,
  ] = useModalOpenState(false);
  const [
    isGameFileEditModalOpen,
    onGameFileEditModalPress,
    onGameFileEditModalClose,
  ] = useModalOpenState(false);
  const [
    isRemoveGameFileModalOpen,
    setRemoveGameFileModalOpen,
    setRemoveGameFileModalClosed,
  ] = useModalOpenState(false);

  const handleRemoveGameFilePress = useCallback(() => {
    onDeleteGameFile(id);

    setRemoveGameFileModalClosed();
  }, [id, onDeleteGameFile, setRemoveGameFileModalClosed]);

  return (
    <TableRow>
      {columns.map((column) => {
        const { name, isVisible } = column;

        if (!isVisible) {
          return null;
        }

        if (name === 'relativePath') {
          return (
            <GameFilePathCell
              key={name}
              className={styles.relativePath}
              relativePath={relativePath}
              path={path}
              sceneName={sceneName}
            />
          );
        }

        if (name === 'componentTitle') {
          return (
            <GameFileComponentCell
              key={name}
              componentType={componentType}
              componentTitle={componentTitle}
            />
          );
        }

        if (name === 'languages') {
          return (
            <TableRowCell key={name} className={styles.languages}>
              {languages && languages.length > 0 ? (
                <GameLanguages languages={languages} />
              ) : null}
            </TableRowCell>
          );
        }

        if (name === 'size') {
          return (
            <TableRowCell
              key={name}
              className={styles.size}
              title={size.toString()}
            >
              {formatBytes(size)}
            </TableRowCell>
          );
        }

        if (name === 'releaseGroup') {
          return (
            <TableRowCell key={name} className={styles.releaseGroup}>
              {releaseGroup}
            </TableRowCell>
          );
        }

        if (name === 'version') {
          return (
            <TableRowCell key={name} className={styles.version}>
              {version}
            </TableRowCell>
          );
        }

        if (name === 'dateAdded') {
          return (
            <RelativeDateCell
              key={name}
              className={styles.dateAdded}
              date={dateAdded}
            />
          );
        }

        if (name === 'actions') {
          return (
            <TableRowCell key={name} className={styles.actions}>
              <IconButton
                title={translate('EditGameFile')}
                name={icons.EDIT}
                onPress={onGameFileEditModalPress}
              />

              <IconButton
                title={translate('Details')}
                name={icons.MEDIA_INFO}
                onPress={onGameFileDetailsModalPress}
              />

              <IconButton
                title={translate('DeleteFile')}
                name={icons.REMOVE}
                onPress={setRemoveGameFileModalOpen}
              />
            </TableRowCell>
          );
        }

        return null;
      })}

      <FileDetailsModal
        isOpen={isGameFileDetailsModalOpen}
        path={path}
        size={size}
        dateAdded={dateAdded}
        sceneName={sceneName}
        releaseGroup={releaseGroup}
        onModalClose={onGameFileDetailsModalClose}
      />

      <FileEditModal
        isOpen={isGameFileEditModalOpen}
        gameFileId={id}
        onModalClose={onGameFileEditModalClose}
      />

      <ConfirmModal
        isOpen={isRemoveGameFileModalOpen}
        kind={kinds.DANGER}
        title={translate('DeleteSelectedGameFiles')}
        message={translate('DeleteSelectedGameFilesHelpText')}
        confirmLabel={translate('Delete')}
        onConfirm={handleRemoveGameFilePress}
        onCancel={setRemoveGameFileModalClosed}
      />
    </TableRow>
  );
}

export default GameFileEditorRow;
