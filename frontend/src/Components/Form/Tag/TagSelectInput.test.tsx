import { render } from '@testing-library/react';
import { platformOptions } from 'Settings/Profiles/Quality/platformOptions';
import TagSelectInput from './TagSelectInput';

type CapturedProps = {
  tags: Array<{ id: number | string; name: string }>;
  tagList: Array<{ id: number | string; name: string }>;
  onTagAdd: (tag: { id: number | string; name: string }) => void;
  onTagDelete: (tag: { index: number; id: number | string }) => void;
};

// jest.mock factories may only reference out-of-scope names prefixed "mock".
const mockRendered: { props: CapturedProps | null } = { props: null };

jest.mock('./TagInput', () => ({
  __esModule: true,
  default: (props: CapturedProps) => {
    mockRendered.props = props;
    return null;
  },
}));

function renderedTagInput(): CapturedProps {
  if (!mockRendered.props) {
    throw new Error('TagInput was not rendered');
  }

  return mockRendered.props;
}

describe('TagSelectInput', () => {
  it('shows the selected platforms the API returns as enum names', () => {
    render(
      <TagSelectInput
        name="preferredPlatforms"
        value={['pc', 'nintendoSwitch']}
        values={platformOptions}
        onChange={jest.fn()}
      />
    );

    expect(renderedTagInput().tags.map((t) => t.name)).toEqual([
      'PC (Windows)',
      'Nintendo Switch',
    ]);
  });

  it('emits the full array of enum names, which is the saved payload, when a platform is added', () => {
    const onChange = jest.fn();

    render(
      <TagSelectInput
        name="preferredPlatforms"
        value={['pc']}
        values={platformOptions}
        onChange={onChange}
      />
    );

    renderedTagInput().onTagAdd({
      id: 'nintendoSwitch',
      name: 'Nintendo Switch',
    });

    expect(onChange).toHaveBeenCalledWith({
      name: 'preferredPlatforms',
      value: ['pc', 'nintendoSwitch'],
    });
  });

  it('emits the remaining enum names when a platform is removed', () => {
    const onChange = jest.fn();

    render(
      <TagSelectInput
        name="preferredPlatforms"
        value={['pc', 'linux']}
        values={platformOptions}
        onChange={onChange}
      />
    );

    renderedTagInput().onTagDelete({ index: 0, id: 'pc' });

    expect(onChange).toHaveBeenCalledWith({
      name: 'preferredPlatforms',
      value: ['linux'],
    });
  });
});
