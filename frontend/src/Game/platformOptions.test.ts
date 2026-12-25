import platformLabel from './platformLabel';
import platformOptions, {
  findUnambiguousPlatform,
  getFallbackFolderPlatform,
  getUnambiguousPlatform,
  isPlatformed,
} from './platformOptions';

jest.mock('Utilities/String/translate', () => ({
  __esModule: true,
  default: (key: string) => key,
}));

describe('isPlatformed', () => {
  it('is false for "any platform" in every spelling', () => {
    expect(isPlatformed(undefined)).toBe(false);
    expect(isPlatformed('')).toBe(false);
    expect(isPlatformed('unknown')).toBe(false);
  });

  it('is true for a named platform', () => {
    expect(isPlatformed('pc')).toBe(true);
  });
});

describe('findUnambiguousPlatform', () => {
  it('returns the one family the platforms name, however often it repeats', () => {
    expect(findUnambiguousPlatform([{ family: 'pc' }, { family: 'pc' }])).toBe(
      'pc'
    );
  });

  it('ignores platforms that name nothing', () => {
    expect(
      findUnambiguousPlatform([{ family: 'unknown' }, {}, { family: 'linux' }])
    ).toBe('linux');
  });

  it('returns PlayStation for a title on PS4 and PS5', () => {
    expect(
      findUnambiguousPlatform([{ family: 'sonyPS4' }, { family: 'sonyPS5' }])
    ).toBe('playStation');
    expect(findUnambiguousPlatform([{ family: 'sonyPS5' }])).toBe('sonyPS5');
    expect(
      findUnambiguousPlatform([{ family: 'sonyPS4' }, { family: 'pc' }])
    ).toBeUndefined();
  });

  it('returns undefined when there is none or more than one', () => {
    expect(findUnambiguousPlatform(undefined)).toBeUndefined();
    expect(findUnambiguousPlatform([{ family: 'unknown' }])).toBeUndefined();
    expect(
      findUnambiguousPlatform([{ family: 'pc' }, { family: 'xbox' }])
    ).toBeUndefined();
  });
});

describe('getUnambiguousPlatform', () => {
  it('answers "unknown" where findUnambiguousPlatform finds nothing', () => {
    expect(getUnambiguousPlatform(undefined)).toBe('unknown');
    expect(getUnambiguousPlatform([{ family: 'pc' }, { family: 'xbox' }])).toBe(
      'unknown'
    );
    expect(getUnambiguousPlatform([{ family: 'xbox' }])).toBe('xbox');
  });
});

describe('getFallbackFolderPlatform', () => {
  it('sends PS4 and PS5, and nothing else, to the PlayStation folder', () => {
    expect(getFallbackFolderPlatform('sonyPS4')).toBe('playStation');
    expect(getFallbackFolderPlatform('sonyPS5')).toBe('playStation');
    expect(getFallbackFolderPlatform('sonyPS3')).toBeUndefined();
    expect(getFallbackFolderPlatform('nintendoSwitch')).toBeUndefined();
    expect(getFallbackFolderPlatform('playStation')).toBeUndefined();
    expect(getFallbackFolderPlatform('pc')).toBeUndefined();
  });
});

describe('platformLabel', () => {
  it('names every listed platform from the one list', () => {
    platformOptions
      .filter((option) => isPlatformed(option.key))
      .forEach((option) => {
        expect(platformLabel(option.key)).toBe(option.value);
      });
  });

  it('uses the compact name only when asked for it', () => {
    expect(platformLabel('pc')).toBe('PC (Windows)');
    expect(platformLabel('pc', true)).toBe('PC');
    expect(platformLabel('nintendoSwitch', true)).toBe('Nintendo Switch');
  });

  it('capitalizes a platform the list does not know', () => {
    expect(platformLabel('sega')).toBe('Sega');
  });
});
