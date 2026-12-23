import { Error } from 'App/State/AppSectionState';
import selectSettings from './selectSettings';

const mapping = { id: 1, host: 'nas', remotePath: '/downloads/' };

function select(saveError?: unknown) {
  return selectSettings(mapping, {}, saveError as Error | undefined);
}

describe('selectSettings', () => {
  it('should put a validation failure on the field it names', () => {
    const { settings, validationErrors } = select({
      status: 400,
      responseJSON: [
        {
          isWarning: false,
          propertyName: 'RemotePath',
          errorMessage: 'Must not start with a space',
          severity: 'error',
        },
      ],
    });

    expect(settings.remotePath.errors).toHaveLength(1);
    expect(validationErrors).toHaveLength(0);
  });

  it('should give the form a 400 that carries one message', () => {
    const { settings, validationErrors } = select({
      status: 400,
      responseJSON: { message: 'RemotePath already configured.' },
    });

    expect(validationErrors.map((e) => e.errorMessage)).toEqual([
      'RemotePath already configured.',
    ]);
    expect(settings.remotePath.errors).toHaveLength(0);
  });

  it.each([
    ['no body', undefined],
    ['an object without a message', { title: 'Bad Request' }],
    ['a plain string', 'Bad Request'],
  ])('should report nothing for a 400 with %s', (_name, responseJSON) => {
    const { validationErrors, validationWarnings } = select({
      status: 400,
      responseJSON,
    });

    expect(validationErrors).toHaveLength(0);
    expect(validationWarnings).toHaveLength(0);
  });
});
