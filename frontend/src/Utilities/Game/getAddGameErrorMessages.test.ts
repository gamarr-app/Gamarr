import getAddGameErrorMessages from './getAddGameErrorMessages';

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

describe('getAddGameErrorMessages', () => {
  it('should give nothing when there is no error', () => {
    expect(getAddGameErrorMessages(null)).toEqual([]);
    expect(getAddGameErrorMessages(undefined, [{ errorMessage: 'x' }])).toEqual(
      []
    );
  });

  it('should show the failures no field displayed', () => {
    const messages = getAddGameErrorMessages(
      { status: 400, responseJSON: [{ propertyName: 'RawgId' }] },
      [{ errorMessage: 'RAWG does not know that id' }, {}]
    );

    expect(messages).toEqual(['RAWG does not know that id']);
  });

  it('should not repeat validation failures that a field already shows', () => {
    const messages = getAddGameErrorMessages({
      status: 400,
      responseJSON: [{ propertyName: 'RootFolderPath' }],
    });

    expect(messages).toEqual([]);
  });

  it('should show the message of an error raised before any request', () => {
    expect(getAddGameErrorMessages({ message: 'AddGameNotFound' })).toEqual([
      'AddGameNotFound',
    ]);
  });

  it('should show the message the server sent', () => {
    const messages = getAddGameErrorMessages({
      status: 500,
      responseJSON: { message: 'Database is locked' },
    });

    expect(messages).toEqual(['Database is locked']);
  });

  it('should still say something when the failure has no message', () => {
    expect(getAddGameErrorMessages({ status: 502 })).toEqual(['AddGameFailed']);
  });
});
