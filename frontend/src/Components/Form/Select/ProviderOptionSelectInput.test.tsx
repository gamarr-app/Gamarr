import { render } from '@testing-library/react';
import { fetchOptions } from 'Store/Actions/providerOptionActions';
import Field from 'typings/Field';
import ProviderOptionSelectInput from './ProviderOptionSelectInput';

const mockOptions = { isFetching: false, values: [] };

// Stable, as the store's dispatch is: it is an effect dependency.
const mockDispatch = jest.fn();

jest.mock('react-redux', () => ({
  useDispatch: () => mockDispatch,
  useSelector: () => mockOptions,
}));

jest.mock('Store/Actions/providerOptionActions', () => ({
  clearOptions: jest.fn(),
  fetchOptions: jest.fn(),
}));

jest.mock('./EnhancedSelectInput', () => () => null);

function renderInput(host: string) {
  return (
    <ProviderOptionSelectInput
      provider="downloadClient"
      providerData={{ fields: [{ name: 'host', value: host } as Field] }}
      name="category"
      value=""
      selectOptionsProviderAction="getCategories"
      onChange={jest.fn()}
    />
  );
}

describe('ProviderOptionSelectInput', () => {
  it('should not fetch the options again on every edit of the form', () => {
    const { rerender } = render(renderInput('a'));

    rerender(renderInput('ab'));
    rerender(renderInput('abc'));

    expect(fetchOptions).toHaveBeenCalledTimes(1);
  });
});
