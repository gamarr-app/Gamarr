import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { RomCheckResult, RomCheckStatus } from './RomCheckReport';

// In the order they are listed: what needs attention first.
export const romCheckStatuses = [
  {
    key: 'badDump',
    label: () => translate('RomCheckBadDump'),
    kind: kinds.DANGER,
  },
  {
    key: 'unknown',
    label: () => translate('Unknown'),
    kind: kinds.WARNING,
  },
  {
    key: 'nameMismatch',
    label: () => translate('RomCheckWronglyNamed'),
    kind: kinds.INFO,
  },
  {
    key: 'notChecked',
    label: () => translate('RomCheckNotChecked'),
    kind: kinds.DEFAULT,
  },
  {
    key: 'verified',
    label: () => translate('Verified'),
    kind: kinds.SUCCESS,
  },
] as const;

export function getRomCheckStatus(status: RomCheckStatus) {
  return romCheckStatuses.find((s) => s.key === status)!;
}

const reasonKeys = {
  contentsDiffer: 'RomCheckReasonContentsDiffer',
  folder: 'RomCheckReasonFolder',
  missing: 'RomCheckReasonMissing',
  unreadable: 'RomCheckReasonUnreadable',
  badArchive: 'RomCheckReasonBadArchive',
  multipleFiles: 'RomCheckReasonMultipleFiles',
  unsupportedArchive: 'RomCheckReasonUnsupportedArchive',
  unsupportedFileType: 'RomCheckReasonUnsupportedFileType',
  discImage: 'RomCheckReasonDiscImage',
};

export function getRomCheckDetails(result: RomCheckResult) {
  const { status, reason, expectedFileName = '', isDuplicate } = result;
  const details = [];

  if (reason !== 'none') {
    details.push(translate(reasonKeys[reason]));
  } else if (status === 'unknown') {
    details.push(translate('RomCheckReasonUnknown'));
  } else if (status === 'badDump') {
    details.push(translate('RomCheckReasonBadDump'));
  } else if (status === 'nameMismatch') {
    details.push(
      translate('RomCheckExpectedName', { fileName: expectedFileName })
    );
  }

  if (isDuplicate) {
    details.push(translate('RomCheckDuplicate'));
  }

  return details.join(' ');
}
