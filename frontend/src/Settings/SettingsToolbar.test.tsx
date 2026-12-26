import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { BlockerFunction, useBlocker } from 'react-router';
import SettingsToolbar from './SettingsToolbar';

import '@testing-library/jest-dom';

jest.mock('react-router', () => ({
  __esModule: true,
  useBeforeUnload: jest.fn(),
  useBlocker: jest.fn(),
}));

jest.mock('Helpers/Hooks/useKeyboardShortcuts', () => ({
  __esModule: true,
  default: () => ({ bindShortcut: jest.fn(), unbindShortcut: jest.fn() }),
}));

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

jest.mock('Components/Page/Toolbar/PageToolbar', () => ({
  __esModule: true,
  default: ({ children }: { children: React.ReactNode }) => <>{children}</>,
}));

jest.mock('Components/Page/Toolbar/PageToolbarSection', () => ({
  __esModule: true,
  default: ({ children }: { children: React.ReactNode }) => <>{children}</>,
}));

jest.mock('Components/Page/Toolbar/PageToolbarButton', () => ({
  __esModule: true,
  default: () => null,
}));

jest.mock('./AdvancedSettingsButton', () => ({
  __esModule: true,
  default: () => null,
}));

jest.mock('./PendingChangesModal', () => ({
  __esModule: true,
  default: ({
    isOpen,
    onConfirm,
    onCancel,
  }: {
    isOpen: boolean;
    onConfirm: () => void;
    onCancel: () => void;
  }) =>
    isOpen ? (
      <>
        <button type="button" onClick={onConfirm}>
          discard
        </button>
        <button type="button" onClick={onCancel}>
          stay
        </button>
      </>
    ) : null,
}));

const useBlockerMock = useBlocker as jest.Mock;

function blocksLeaving(from: string, to: string) {
  const shouldBlock = useBlockerMock.mock.lastCall?.[0] as BlockerFunction;

  return shouldBlock({
    currentLocation: { pathname: from },
    nextLocation: { pathname: to },
  } as Parameters<BlockerFunction>[0]);
}

describe('SettingsToolbar', () => {
  const proceed = jest.fn();
  const reset = jest.fn();

  beforeEach(() => {
    jest.clearAllMocks();
    useBlockerMock.mockReturnValue({ state: 'unblocked' });
  });

  it('should only hold back leaving the page with unsaved changes', () => {
    const { rerender } = render(<SettingsToolbar hasPendingChanges={false} />);

    expect(blocksLeaving('/settings/general', '/settings/ui')).toBe(false);

    rerender(<SettingsToolbar hasPendingChanges={true} />);

    expect(blocksLeaving('/settings/general', '/settings/ui')).toBe(true);
    expect(blocksLeaving('/settings/general', '/settings/general')).toBe(false);
    expect(screen.queryByText('discard')).not.toBeInTheDocument();
  });

  it('should let the held navigation through when changes are discarded', () => {
    useBlockerMock.mockReturnValue({ state: 'blocked', proceed, reset });

    render(<SettingsToolbar hasPendingChanges={true} />);
    fireEvent.click(screen.getByText('discard'));

    expect(proceed).toHaveBeenCalledTimes(1);
    expect(reset).not.toHaveBeenCalled();
  });

  it('should cancel the held navigation when the user stays', () => {
    useBlockerMock.mockReturnValue({ state: 'blocked', proceed, reset });

    render(<SettingsToolbar hasPendingChanges={true} />);
    fireEvent.click(screen.getByText('stay'));

    expect(reset).toHaveBeenCalledTimes(1);
    expect(proceed).not.toHaveBeenCalled();
  });
});
