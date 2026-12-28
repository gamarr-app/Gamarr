import { fireEvent, render, screen } from '@testing-library/react';
import { ReactNode } from 'react';
import InteractiveImportModalContent from './InteractiveImportModalContent';

import '@testing-library/jest-dom';

const mockDispatch = jest.fn();

const mockState = {
  isFetching: false,
  isPopulated: false,
  error: null,
  items: [],
  originalItems: [],
  isDeleting: false,
  deleteError: null,
};

jest.mock('react-redux', () => ({
  useDispatch: () => mockDispatch,
  useSelector: () => mockState,
}));

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

jest.mock('Store/Actions/interactiveImportActions', () => ({
  clearInteractiveImport: () => ({ type: 'clear' }),
  fetchInteractiveImportItems: () => ({ type: 'fetch' }),
  reprocessInteractiveImportItems: jest.fn(),
  setInteractiveImportMode: jest.fn(),
  setInteractiveImportSort: () => ({ type: 'sort' }),
  updateInteractiveImportItems: jest.fn(),
}));

jest.mock('Store/Actions/commandActions', () => ({
  executeCommand: jest.fn(),
}));

jest.mock('Store/Actions/gameFileActions', () => ({
  deleteGameFiles: jest.fn(),
  updateGameFiles: jest.fn(),
}));

jest.mock('Store/Selectors/createClientSideCollectionSelector', () => ({
  __esModule: true,
  default: () => () => ({}),
}));

jest.mock('Components/Menu/Menu', () => ({
  __esModule: true,
  default: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

jest.mock('Components/Menu/MenuButton', () => ({
  __esModule: true,
  default: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

jest.mock('Components/Menu/MenuContent', () => ({
  __esModule: true,
  default: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

jest.mock('Components/Menu/SelectedMenuItem', () => ({
  __esModule: true,
  default: ({
    name,
    children,
    onPress,
  }: {
    name: string;
    children: ReactNode;
    onPress: (name: string) => void;
  }) => <button onClick={() => onPress(name)}>{children}</button>,
}));

jest.mock('Components/Modal/ModalContent', () => ({
  __esModule: true,
  default: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

jest.mock('Components/Modal/ModalHeader', () => ({
  __esModule: true,
  default: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

jest.mock('Components/Modal/ModalBody', () => ({
  __esModule: true,
  default: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

jest.mock('Components/Modal/ModalFooter', () => ({
  __esModule: true,
  default: ({ children }: { children: ReactNode }) => <div>{children}</div>,
}));

jest.mock('Components/Modal/ConfirmModal', () => () => null);
jest.mock('Components/Form/SelectInput', () => () => null);
jest.mock('Components/Icon', () => () => null);
jest.mock('Components/Link/Button', () => () => null);
jest.mock('Components/Link/SpinnerButton', () => () => null);
jest.mock('Components/Loading/LoadingIndicator', () => () => null);
jest.mock('Components/Table/Table', () => () => null);
jest.mock('Components/Table/TableBody', () => () => null);
jest.mock('InteractiveImport/Game/SelectGameModal', () => () => null);
jest.mock(
  'InteractiveImport/IndexerFlags/SelectIndexerFlagsModal',
  () => () => null
);
jest.mock('InteractiveImport/Language/SelectLanguageModal', () => () => null);
jest.mock('InteractiveImport/Quality/SelectQualityModal', () => () => null);
jest.mock(
  'InteractiveImport/ReleaseGroup/SelectReleaseGroupModal',
  () => () => null
);
jest.mock('InteractiveImport/Version/SelectVersionModal', () => () => null);
jest.mock('./DeleteGameFilesMessage', () => () => null);
jest.mock('./InteractiveImportRow', () => () => null);

function dispatchedTypes() {
  return mockDispatch.mock.calls.map(([action]) => action.type);
}

describe('InteractiveImportModalContent', () => {
  beforeEach(() => {
    mockDispatch.mockClear();
  });

  it('should only fetch when the filter changes, and clear on unmount', () => {
    const { unmount } = render(
      <InteractiveImportModalContent
        downloadId="abc"
        modalTitle="Manual Import"
        showFilterExistingFiles={true}
        onModalClose={jest.fn()}
      />
    );

    mockDispatch.mockClear();

    fireEvent.click(screen.getByRole('button', { name: 'UnmappedFilesOnly' }));

    expect(dispatchedTypes()).toEqual(['fetch']);

    mockDispatch.mockClear();

    unmount();

    expect(dispatchedTypes()).toEqual(['clear']);
  });
});
