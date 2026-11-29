import { useCallback, useState } from 'react';
import { Error } from 'App/State/AppSectionState';
import Card from 'Components/Card';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import Tooltip from 'Components/Tooltip/Tooltip';
import { icons, kinds, tooltipPositions } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import EditQualityProfileModal from './EditQualityProfileModal';
import styles from './QualityProfile.css';

interface QualityItem {
  id: number;
  name: string;
  quality?: { id: number; name: string };
  allowed: boolean;
  items?: Array<{ quality: { id: number; name: string } }>;
}

interface QualityProfileProps {
  id: number;
  name: string;
  upgradeAllowed: boolean;
  cutoff: number;
  items: QualityItem[];
  isDeleting: boolean;
  deleteError?: Error | null;
  onConfirmDeleteQualityProfile: (id: number) => void;
  onCloneQualityProfilePress: (id: number) => void;
}

function getDeleteErrorMessage(error: Error) {
  const json = error.responseJSON;

  if (json && !Array.isArray(json) && json.message) {
    return json.message;
  }

  return translate('DeleteQualityProfileFailed');
}

function QualityProfile({
  id,
  name,
  upgradeAllowed,
  cutoff,
  items,
  isDeleting,
  deleteError,
  onConfirmDeleteQualityProfile,
  onCloneQualityProfilePress,
}: QualityProfileProps) {
  const [isEditQualityProfileModalOpen, setIsEditQualityProfileModalOpen] =
    useState(false);
  const [isDeleteQualityProfileModalOpen, setIsDeleteQualityProfileModalOpen] =
    useState(false);

  const [deleteAttempted, setDeleteAttempted] = useState(false);

  // A failed delete (e.g. the profile is in use) must be shown, otherwise the
  // button looks like it did nothing.
  const failureMessage =
    deleteAttempted && !isDeleting && deleteError
      ? getDeleteErrorMessage(deleteError)
      : null;

  const handleEditQualityProfilePress = useCallback(() => {
    setIsEditQualityProfileModalOpen(true);
  }, []);

  const handleEditQualityProfileModalClose = useCallback(() => {
    setIsEditQualityProfileModalOpen(false);
  }, []);

  const handleDeleteQualityProfilePress = useCallback(() => {
    setIsEditQualityProfileModalOpen(false);
    setDeleteAttempted(false);
    setIsDeleteQualityProfileModalOpen(true);
  }, []);

  const handleDeleteQualityProfileModalClose = useCallback(() => {
    setDeleteAttempted(false);
    setIsDeleteQualityProfileModalOpen(false);
  }, []);

  const handleConfirmDeleteQualityProfile = useCallback(() => {
    setDeleteAttempted(true);
    onConfirmDeleteQualityProfile(id);
  }, [id, onConfirmDeleteQualityProfile]);

  const handleCloneQualityProfilePress = useCallback(() => {
    onCloneQualityProfilePress(id);
  }, [id, onCloneQualityProfilePress]);

  return (
    <Card
      className={styles.qualityProfile}
      overlayContent={true}
      onPress={handleEditQualityProfilePress}
    >
      <div className={styles.nameContainer}>
        <div className={styles.name}>{name}</div>

        <IconButton
          className={styles.cloneButton}
          title={translate('CloneProfile')}
          name={icons.CLONE}
          onPress={handleCloneQualityProfilePress}
        />
      </div>

      <div className={styles.qualities}>
        {items.map((item) => {
          if (!item.allowed) {
            return null;
          }

          if (item.quality) {
            const isCutoff = upgradeAllowed && item.quality.id === cutoff;

            return (
              <Label
                key={item.quality.id}
                kind={isCutoff ? kinds.INFO : kinds.DEFAULT}
                title={
                  isCutoff
                    ? translate('UpgradeUntilThisQualityIsMetOrExceeded')
                    : undefined
                }
              >
                {item.quality.name}
              </Label>
            );
          }

          const isCutoff = upgradeAllowed && item.id === cutoff;

          return (
            <Tooltip
              key={item.id}
              className={styles.tooltipLabel}
              anchor={
                <Label
                  kind={isCutoff ? kinds.INFO : kinds.DEFAULT}
                  title={isCutoff ? translate('Cutoff') : undefined}
                >
                  {item.name}
                </Label>
              }
              tooltip={
                <div>
                  {item.items?.map((groupItem) => {
                    return (
                      <Label
                        key={groupItem.quality.id}
                        kind={isCutoff ? kinds.INFO : kinds.DEFAULT}
                        title={isCutoff ? translate('Cutoff') : undefined}
                      >
                        {groupItem.quality.name}
                      </Label>
                    );
                  })}
                </div>
              }
              kind={kinds.INVERSE}
              position={tooltipPositions.TOP}
            />
          );
        })}
      </div>

      <EditQualityProfileModal
        id={id}
        isOpen={isEditQualityProfileModalOpen}
        onModalClose={handleEditQualityProfileModalClose}
        onDeleteQualityProfilePress={handleDeleteQualityProfilePress}
      />

      <ConfirmModal
        isOpen={isDeleteQualityProfileModalOpen}
        kind={kinds.DANGER}
        title={translate('DeleteQualityProfile')}
        message={
          <div>
            <div>{translate('DeleteQualityProfileMessageText', { name })}</div>
            {failureMessage ? (
              <div className={styles.deleteError}>{failureMessage}</div>
            ) : null}
          </div>
        }
        confirmLabel={translate('Delete')}
        isSpinning={isDeleting}
        onConfirm={handleConfirmDeleteQualityProfile}
        onCancel={handleDeleteQualityProfileModalClose}
      />
    </Card>
  );
}

export default QualityProfile;
