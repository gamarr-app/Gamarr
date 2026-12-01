import { render } from '@testing-library/react';
import { platformOptions } from 'Settings/Profiles/Quality/platformOptions';
import TagSelectInput from './TagSelectInput';

type CapturedProps = {
  tags: Array<{ id: number | string; name: string }>;
  tagList: Array<{ id: number | string; name: string }>;
  onTagAdd: (tag: { id: number | string; name: string }) => void;
  onTagDelete: (tag: { index: number; id: number | string }) => void;
};

let captured: CapturedProps;

jest.mock('./TagInput', () => ({
  __esModule: true,
  default: (props: CapturedProps) => {
    captured = props;
    return null;
  },
}));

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

    expect(captured.tags.map((t) => t.name)).toEqual(['PC', 'Nintendo Switch']);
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

    captured.onTagAdd({ id: 'nintendoSwitch', name: 'Nintendo Switch' });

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

    captured.onTagDelete({ index: 0, id: 'pc' });

    expect(onChange).toHaveBeenCalledWith({
      name: 'preferredPlatforms',
      value: ['linux'],
    });
  });
});
