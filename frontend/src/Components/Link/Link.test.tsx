import { render, screen } from '@testing-library/react';
import { ReactNode } from 'react';
import Link from './Link';

import '@testing-library/jest-dom';

// react-router is ESM-only and jest can't load it. A stand-in router link that
// exposes the `to` it was handed is enough: the real router adds its basename
// (the URL base) in front of that value, so Link must not add it a second time.
jest.mock('react-router', () => ({
  __esModule: true,
  Link: ({ to, children }: { to: string; children: ReactNode }) => (
    <a data-to={to}>{children}</a>
  ),
}));

describe('Link', () => {
  beforeEach(() => {
    window.Gamarr = { urlBase: '/gamarr' } as typeof window.Gamarr;
  });

  it('hands the router a path relative to its basename', () => {
    render(<Link to="/system/logs/files">Files</Link>);

    expect(screen.getByText('Files')).toHaveAttribute(
      'data-to',
      '/system/logs/files'
    );
  });

  it('adds the leading slash when the path has none', () => {
    render(<Link to="system/logs/files">Files</Link>);

    expect(screen.getByText('Files')).toHaveAttribute(
      'data-to',
      '/system/logs/files'
    );
  });

  it('leaves the URL base to the caller for links outside the router', () => {
    render(
      <Link to="/gamarr/logout" noRouter={true}>
        Logout
      </Link>
    );

    expect(screen.getByText('Logout')).toHaveAttribute(
      'href',
      '/gamarr/logout'
    );
  });
});
