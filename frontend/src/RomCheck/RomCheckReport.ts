export type RomCheckStatus =
  'verified' | 'nameMismatch' | 'unknown' | 'badDump' | 'notChecked';

export type RomCheckReason =
  | 'none'
  | 'contentsDiffer'
  | 'folder'
  | 'missing'
  | 'unreadable'
  | 'badArchive'
  | 'multipleFiles'
  | 'unsupportedArchive'
  | 'unsupportedFileType'
  | 'discImage';

export interface RomCheckResult {
  id: number;
  gameId: number;
  gameFileId: number;
  relativePath: string;
  status: RomCheckStatus;
  reason: RomCheckReason;
  expectedFileName?: string;
  isDuplicate: boolean;
  checkedAt: string;
}

export default interface RomCheckReport {
  hasCatalogs: boolean;
  fileCount: number;
  results: RomCheckResult[];
}
