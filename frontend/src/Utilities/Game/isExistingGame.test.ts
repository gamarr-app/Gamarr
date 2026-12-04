import isExistingGame, {
  getImportPlatform,
  getPlatformForPath,
  getUncoveredPlatforms,
  hasGameIdentity,
  isExistingGameOnPlatform,
  isSameGame,
} from './isExistingGame';

describe('hasGameIdentity', () => {
  it('should be false for a missing game', () => {
    expect(hasGameIdentity(undefined)).toBe(false);
    expect(hasGameIdentity(null)).toBe(false);
  });

  it('should be false when both ids are zero', () => {
    expect(hasGameIdentity({ steamAppId: 0, igdbId: 0 })).toBe(false);
  });

  it('should be false when both ids are absent', () => {
    expect(hasGameIdentity({})).toBe(false);
  });

  it('should be true for a steam app id', () => {
    expect(hasGameIdentity({ steamAppId: 440, igdbId: 0 })).toBe(true);
  });

  it('should be true for an igdb id', () => {
    expect(hasGameIdentity({ steamAppId: 0, igdbId: 1234 })).toBe(true);
  });
});

describe('isSameGame', () => {
  it('should match on steam app id', () => {
    expect(
      isSameGame({ steamAppId: 440, igdbId: 0 }, { steamAppId: 440, igdbId: 0 })
    ).toBe(true);
  });

  it('should not match different steam app ids that share a zero igdb id', () => {
    expect(
      isSameGame({ steamAppId: 440, igdbId: 0 }, { steamAppId: 570, igdbId: 0 })
    ).toBe(false);
  });

  it('should fall back to igdb id when steam app ids are missing', () => {
    expect(isSameGame({ igdbId: 1234 }, { igdbId: 1234 })).toBe(true);
    expect(isSameGame({ igdbId: 1234 }, { igdbId: 5678 })).toBe(false);
  });

  it('should never match two unidentified games', () => {
    expect(
      isSameGame({ steamAppId: 0, igdbId: 0 }, { steamAppId: 0, igdbId: 0 })
    ).toBe(false);
  });

  it('should be false when either side is missing', () => {
    expect(isSameGame(undefined, { steamAppId: 440 })).toBe(false);
    expect(isSameGame({ steamAppId: 440 }, undefined)).toBe(false);
  });
});

describe('isExistingGame', () => {
  // Every Steam-sourced lookup result carries igdbId 0, and so does every
  // Steam-added library game. Matching on igdbId alone made every import row
  // look like it was already in the library, which disabled every checkbox.
  const library = [
    { steamAppId: 440, igdbId: 0 },
    { steamAppId: 570, igdbId: 0 },
  ];

  it('should not treat an unmatched steam result as existing just because igdb ids are both zero', () => {
    expect(isExistingGame(library, { steamAppId: 730, igdbId: 0 })).toBe(false);
  });

  it('should treat a matching steam app id as existing', () => {
    expect(isExistingGame(library, { steamAppId: 440, igdbId: 0 })).toBe(true);
  });

  it('should be false for a game with no usable id', () => {
    expect(isExistingGame(library, { steamAppId: 0, igdbId: 0 })).toBe(false);
  });

  it('should be false when no game is given', () => {
    expect(isExistingGame(library, undefined)).toBe(false);
  });

  it('should be false against an empty library', () => {
    expect(isExistingGame([], { steamAppId: 440, igdbId: 0 })).toBe(false);
  });

  it('should match on igdb id when neither side has a steam app id', () => {
    expect(isExistingGame([{ igdbId: 1234 }], { igdbId: 1234 })).toBe(true);
    expect(isExistingGame([{ igdbId: 1234 }], { igdbId: 5678 })).toBe(false);
  });
});

describe('isExistingGameOnPlatform', () => {
  const celeste = { steamAppId: 504230, igdbId: 0 };

  it('should not treat the PC row as the Switch copy', () => {
    const games = [{ ...celeste, platform: 'pc' }];

    expect(isExistingGameOnPlatform(games, celeste, 'nintendoSwitch')).toBe(
      false
    );
    expect(isExistingGameOnPlatform(games, celeste, 'pc')).toBe(true);
  });

  it('should not let a legacy platform-agnostic row cover a specific platform', () => {
    const games = [{ ...celeste, platform: 'unknown' }];

    expect(isExistingGameOnPlatform(games, celeste, 'nintendoSwitch')).toBe(
      false
    );
    expect(isExistingGameOnPlatform(games, celeste)).toBe(true);
  });

  it('should keep a multi-platform result addable until every platform is covered', () => {
    const platforms = [{ family: 'pc' }, { family: 'nintendoSwitch' }];

    expect(
      isExistingGameOnPlatform(
        [{ ...celeste, platform: 'pc' }],
        celeste,
        undefined,
        platforms
      )
    ).toBe(false);
    expect(
      isExistingGameOnPlatform(
        [
          { ...celeste, platform: 'pc' },
          { ...celeste, platform: 'nintendoSwitch' },
        ],
        celeste,
        undefined,
        platforms
      )
    ).toBe(true);
  });

  it('should fall back to any matching row without platform information', () => {
    expect(
      isExistingGameOnPlatform([{ ...celeste, platform: 'pc' }], celeste)
    ).toBe(true);
  });

  it('should not match an unrelated or unidentified game', () => {
    expect(
      isExistingGameOnPlatform(
        [{ steamAppId: 1, platform: 'pc' }],
        celeste,
        'pc'
      )
    ).toBe(false);
    expect(
      isExistingGameOnPlatform([{ platform: 'pc' }], { igdbId: 0 }, 'pc')
    ).toBe(false);
  });
});

describe('getPlatformForPath', () => {
  const mappings = [
    { platform: 'pc', path: '/roms/win/roms' },
    { platform: 'nintendoSwitch', path: '/roms/switch/roms/' },
    { platform: 'unknown', path: '/media/games' },
  ];

  it('should resolve the platform of a folder under its mapping', () => {
    expect(getPlatformForPath(mappings, '/roms/win/roms/Celeste (2018)')).toBe(
      'pc'
    );
    expect(
      getPlatformForPath(mappings, '/roms/switch/roms/Celeste (2018)')
    ).toBe('nintendoSwitch');
  });

  it('should resolve the mapped folder itself', () => {
    expect(getPlatformForPath(mappings, '/roms/switch/roms')).toBe(
      'nintendoSwitch'
    );
  });

  it('should not match a sibling that shares a prefix', () => {
    expect(getPlatformForPath(mappings, '/roms/win/romsfoo/x')).toBeUndefined();
  });

  it('should ignore the catch-all mapping and a missing path', () => {
    expect(getPlatformForPath(mappings, '/media/games/x')).toBeUndefined();
    expect(getPlatformForPath(mappings, undefined)).toBeUndefined();
  });

  it('should prefer the deepest mapping', () => {
    expect(
      getPlatformForPath(
        [
          { platform: 'pc', path: '/roms' },
          { platform: 'nintendoSwitch', path: '/roms/switch' },
        ],
        '/roms/switch/x'
      )
    ).toBe('nintendoSwitch');
  });
});

describe('getUncoveredPlatforms', () => {
  const celeste = { steamAppId: 504230, igdbId: 0 };
  const platforms = [
    { family: 'pc' },
    { family: 'nintendoSwitch' },
    { family: 'xbox' },
  ];

  it('should list the platforms the library does not cover yet, known ones first', () => {
    const uncovered = getUncoveredPlatforms(
      [{ ...celeste, platform: 'pc' }],
      celeste,
      platforms
    );

    expect(uncovered?.slice(0, 2)).toEqual(['nintendoSwitch', 'xbox']);
    expect(uncovered).toContain('playStation');
    expect(uncovered).not.toContain('pc');
    expect(uncovered).not.toContain('unknown');
  });

  it('should be unrestricted when the title is not in the library', () => {
    expect(getUncoveredPlatforms([], celeste, platforms)).toBeNull();
  });

  it('should offer every platform when only an agnostic row exists', () => {
    expect(
      getUncoveredPlatforms(
        [{ ...celeste, platform: 'unknown' }],
        celeste,
        platforms
      )?.slice(0, 3)
    ).toEqual(['pc', 'nintendoSwitch', 'xbox']);
  });

  it('should offer consoles for a title whose metadata only names PC', () => {
    const uncovered = getUncoveredPlatforms(
      [{ ...celeste, platform: 'pc' }],
      celeste,
      [{ family: 'pc' }]
    );

    expect(uncovered).toContain('nintendoSwitch');
    expect(uncovered).not.toContain('pc');
  });
});

describe('getImportPlatform', () => {
  const mappings = [{ platform: 'nintendoSwitch', path: '/roms/switch' }];

  it('should prefer the platform root folder over the metadata', () => {
    expect(
      getImportPlatform(mappings, '/roms/switch/x', {
        platforms: [{ family: 'pc' }],
      })
    ).toBe('nintendoSwitch');
  });

  it('should fall back to the one platform the metadata names', () => {
    expect(
      getImportPlatform(mappings, '/other/x', {
        platforms: [{ family: 'pc' }, { family: 'pc' }],
      })
    ).toBe('pc');
  });

  it('should be platform-agnostic for an unmapped path and an ambiguous game', () => {
    expect(
      getImportPlatform(mappings, '/other/x', {
        platforms: [{ family: 'pc' }, { family: 'xbox' }],
      })
    ).toBeUndefined();
    expect(getImportPlatform(mappings, '/other/x', null)).toBeUndefined();
  });
});
