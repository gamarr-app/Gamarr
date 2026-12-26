import { render, screen } from '@testing-library/react';
import React, { ComponentProps } from 'react';
import AuthenticationRequiredModalContent from 'FirstRun/AuthenticationRequiredModalContent';
import EditCustomFormatModalContent from 'Settings/CustomFormats/CustomFormats/EditCustomFormatModalContent';
import DownloadClientOptions from 'Settings/DownloadClients/Options/DownloadClientOptions';
import GeneralSettings from 'Settings/General/GeneralSettings';
import ImportListOptions from 'Settings/ImportLists/Options/ImportListOptions';
import IndexerOptions from 'Settings/Indexers/Options/IndexerOptions';
import Naming from 'Settings/MediaManagement/Naming/Naming';
import MetadataOptions from 'Settings/Metadata/Options/MetadataOptions';
import UISettings from 'Settings/UI/UISettings';

import '@testing-library/jest-dom';

// Failures without a property name belong to no field, so only the form itself
// can show them
const mockFailures = [
  { propertyName: '', errorMessage: 'Save was rejected', isWarning: false },
  { propertyName: '', errorMessage: 'Check the value', isWarning: true },
];

function mockSection(item: Record<string, unknown>) {
  return {
    isFetching: false,
    isPopulated: true,
    isSaving: false,
    error: null,
    saveError: { status: 400, responseJSON: mockFailures },
    pendingChanges: {},
    item,
  };
}

const mockState = {
  commands: { items: [] },
  settings: {
    advancedSettings: true,
    languages: { ...mockSection({}), items: [] },
    general: mockSection({ authenticationMethod: 'none' }),
    ui: mockSection({ gameInfoLanguage: 1, uiLanguage: 1 }),
    naming: mockSection({
      renameGames: false,
      replaceIllegalCharacters: false,
      gameFolderFormat: '',
    }),
    namingExamples: { item: {}, isPopulated: false },
    importListOptions: mockSection({ listSyncLevel: 'disabled' }),
    indexerOptions: mockSection({ minimumAge: 0 }),
    downloadClientOptions: mockSection({ autoRedownloadFailed: false }),
    metadataOptions: mockSection({ certificationCountry: 'us' }),
  },
};

function mockNothing() {
  return { __esModule: true, default: () => null };
}

function mockChildren() {
  return {
    __esModule: true,
    default: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  };
}

function mockAction() {
  return { type: 'MOCK' };
}

const mockDispatch = jest.fn();

jest.mock('react-redux', () => ({
  useDispatch: () => mockDispatch,
  useSelector: (selector: (state: unknown) => unknown) => selector(mockState),
}));

jest.mock('Store/Actions/baseActions', () => ({
  clearPendingChanges: () => mockAction(),
}));

jest.mock('Store/Actions/systemActions', () => ({
  fetchStatus: () => mockAction(),
  restart: () => mockAction(),
}));

jest.mock('Store/Actions/settingsActions', () => ({
  fetchDownloadClientOptions: () => mockAction(),
  fetchGeneralSettings: () => mockAction(),
  fetchImportListOptions: () => mockAction(),
  fetchIndexerOptions: () => mockAction(),
  fetchMetadataOptions: () => mockAction(),
  fetchNamingExamples: () => mockAction(),
  fetchNamingSettings: () => mockAction(),
  fetchUISettings: () => mockAction(),
}));

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

jest.mock('Utilities/createAjaxRequest', () => ({
  __esModule: true,
  default: () => ({ request: { done: () => ({ fail: () => null }) } }),
}));

jest.mock('Styles/Themes', () => ({ __esModule: true, default: {} }));
jest.mock('System/useIsWindowsService', () => ({
  __esModule: true,
  default: () => false,
}));

jest.mock('Components/Page/PageContent', () => mockChildren());
jest.mock('Components/Page/PageContentBody', () => mockChildren());
jest.mock('Components/Modal/ModalBody', () => mockChildren());
jest.mock('Components/Modal/ModalContent', () => mockChildren());
jest.mock('Components/Modal/ModalFooter', () => mockChildren());
jest.mock('Components/Modal/ModalHeader', () => mockChildren());

jest.mock('Components/Card', () => mockNothing());
jest.mock('Components/Icon', () => mockNothing());
jest.mock('Components/Link/Button', () => mockNothing());
jest.mock('Components/Link/SpinnerErrorButton', () => mockNothing());
jest.mock('Components/Modal/ConfirmModal', () => mockNothing());
jest.mock('Components/Form/FormInputButton', () => mockNothing());
jest.mock('Components/Form/FormInputGroup', () => mockNothing());
jest.mock('Components/Form/Select/EnhancedSelectInput', () => mockNothing());
jest.mock('Settings/SettingsToolbar', () => mockNothing());
jest.mock('Settings/General/AnalyticSettings', () => mockNothing());
jest.mock('Settings/General/BackupSettings', () => mockNothing());
jest.mock('Settings/General/HostSettings', () => mockNothing());
jest.mock('Settings/General/LoggingSettings', () => mockNothing());
jest.mock('Settings/General/ProxySettings', () => mockNothing());
jest.mock('Settings/General/UpdateSettings', () => mockNothing());
jest.mock('Settings/General/SecuritySettings', () => ({
  ...mockNothing(),
  authenticationMethodOptions: [],
  authenticationRequiredOptions: [],
}));
jest.mock('Settings/MediaManagement/Naming/ComponentFormatFields', () =>
  mockNothing()
);
jest.mock('Settings/MediaManagement/Naming/NamingModal', () => mockNothing());
jest.mock('Settings/MediaManagement/Naming/RenameProfileField', () =>
  mockNothing()
);
jest.mock('Settings/CustomFormats/CustomFormats/ImportCustomFormatModal', () =>
  mockNothing()
);
jest.mock(
  'Settings/CustomFormats/CustomFormats/Specifications/AddSpecificationModal',
  () => mockNothing()
);
jest.mock(
  'Settings/CustomFormats/CustomFormats/Specifications/EditSpecificationModal',
  () => mockNothing()
);
jest.mock(
  'Settings/CustomFormats/CustomFormats/Specifications/Specification',
  () => mockNothing()
);

const childProps = {
  setChildSave: jest.fn(),
  onChildStateChange: jest.fn(),
};

const customFormatProps = {
  isFetching: false,
  isSaving: false,
  item: {
    name: { value: '' },
    includeCustomFormatWhenRenaming: { value: false },
  },
  specificationsPopulated: true,
  specifications: [],
  validationErrors: mockFailures.filter((failure) => !failure.isWarning),
  validationWarnings: mockFailures.filter((failure) => failure.isWarning),
} as unknown as ComponentProps<typeof EditCustomFormatModalContent>;

describe('a rejected save', () => {
  it.each([
    ['general settings', () => <GeneralSettings />],
    ['UI settings', () => <UISettings />],
    ['naming', () => <Naming />],
    ['import list options', () => <ImportListOptions {...childProps} />],
    ['indexer options', () => <IndexerOptions {...childProps} />],
    [
      'download client options',
      () => <DownloadClientOptions {...childProps} />,
    ],
    ['metadata options', () => <MetadataOptions {...childProps} />],
    ['authentication required', () => <AuthenticationRequiredModalContent />],
    [
      'custom format',
      () => <EditCustomFormatModalContent {...customFormatProps} />,
    ],
  ])('should be explained on the %s form', (_, form) => {
    render(form());

    expect(screen.getByText('Save was rejected')).toBeInTheDocument();
    expect(screen.getByText('Check the value')).toBeInTheDocument();
  });
});
