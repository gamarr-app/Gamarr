import { render, screen } from '@testing-library/react';
import UpdateChanges from './UpdateChanges';

import '@testing-library/jest-dom';

describe('UpdateChanges', () => {
  it('renders one list item per change', () => {
    render(<UpdateChanges title="New" changes={['First', 'Second']} />);

    expect(screen.getAllByRole('listitem')).toHaveLength(2);
  });

  it('splits an entry holding several lines into separate list items', () => {
    render(
      <UpdateChanges title="New" changes={['* First\n* Second\r\n\n- Third']} />
    );

    const items = screen.getAllByRole('listitem');

    expect(items.map((item) => item.textContent)).toEqual([
      'First',
      'Second',
      'Third',
    ]);
  });

  it('renders nothing when every entry is blank', () => {
    const { container } = render(
      <UpdateChanges title="New" changes={['', '\n  \n']} />
    );

    expect(container).toBeEmptyDOMElement();
  });

  it('does not repeat an identical change', () => {
    render(<UpdateChanges title="New" changes={['Same', 'Same\nSame']} />);

    expect(screen.getAllByRole('listitem')).toHaveLength(1);
  });
});
