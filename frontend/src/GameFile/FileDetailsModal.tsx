import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import GameFileDetails from './GameFileDetails';

interface FileDetailsModalProps {
  isOpen: boolean;
  onModalClose: () => void;
  path?: string;
  size?: number;
  dateAdded?: string;
  sceneName?: string;
  releaseGroup?: string;
}

function FileDetailsModal(props: FileDetailsModalProps) {
  const {
    isOpen,
    onModalClose,
    path,
    size,
    dateAdded,
    sceneName,
    releaseGroup,
  } = props;

  return (
    <Modal isOpen={isOpen} size={sizes.MEDIUM} onModalClose={onModalClose}>
      <ModalContent onModalClose={onModalClose}>
        <ModalHeader>{translate('Details')}</ModalHeader>

        <ModalBody>
          <GameFileDetails
            path={path}
            size={size}
            dateAdded={dateAdded}
            sceneName={sceneName}
            releaseGroup={releaseGroup}
          />
        </ModalBody>

        <ModalFooter>
          <Button onPress={onModalClose}>{translate('Close')}</Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}

export default FileDetailsModal;
