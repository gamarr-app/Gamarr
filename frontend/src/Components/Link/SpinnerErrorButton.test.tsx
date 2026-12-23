import { render, screen } from '@testing-library/react';
import React from 'react';
import { Error } from 'App/State/AppSectionState';
import SpinnerErrorButton from './SpinnerErrorButton';

import '@testing-library/jest-dom';

// react-router is ESM-only and jest can't load it. The button renders no link.
jest.mock('react-router', () => ({
  __esModule: true,
  Link: () => null,
}));

jest.mock('Components/Icon', () => ({
  __esModule: true,
  default: ({ kind }: { kind?: string }) => (
    <span data-testid={`icon-${kind}`} />
  ),
}));

function finishWith(error: unknown) {
  const { rerender } = render(
    <SpinnerErrorButton isSpinning={true}>Save</SpinnerErrorButton>
  );

  rerender(
    <SpinnerErrorButton isSpinning={false} error={error as Error}>
      Save
    </SpinnerErrorButton>
  );
}

describe('SpinnerErrorButton', () => {
  it.each([
    ['one message', { message: 'RemotePath already configured.' }],
    ['no body', undefined],
    ['a validation error', [{ isWarning: false }]],
  ])('should show an error for a 400 with %s', (_name, responseJSON) => {
    finishWith({ status: 400, responseJSON });

    expect(screen.getByTestId('icon-danger')).toBeInTheDocument();
  });

  it('should show a warning when every failure is a warning', () => {
    finishWith({ status: 400, responseJSON: [{ isWarning: true }] });

    expect(screen.getByTestId('icon-warning')).toBeInTheDocument();
  });
});
