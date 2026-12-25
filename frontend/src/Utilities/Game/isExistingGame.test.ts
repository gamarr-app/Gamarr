import isExistingGame, {
  findGameByIdentity,
  getGameRowId,
  getGameTitleSlug,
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

describe('a library entry stored as generic PlayStation', () => {
  const game = { steamAppId: 0, igdbId: 1942 };
  const library = [{ ...game, platform: 'playStation' }];
  const platforms = [{ family: 'sonyPS4' }, { family: 'sonyPS5' }];

  it('should still cover the title once its metadata names PS4 and PS5', () => {
    expect(isExistingGameOnPlatform(library, game, undefined, platforms)).toBe(
      true
    );
    expect(isExistingGameOnPlatform(library, game, 'sonyPS5')).toBe(true);

    const uncovered = getUncoveredPlatforms(library, game, platforms);

    expect(uncovered).not.toContain('sonyPS4');
    expect(uncovered).not.toContain('sonyPS5');
    expect(uncovered).toContain('sonyPS3');
  });

  it('should keep PS4 and PS5 apart', () => {
    const ps4 = [{ ...game, platform: 'sonyPS4' }];

    expect(isExistingGameOnPlatform(ps4, game, 'sonyPS5')).toBe(false);
    expect(getUncoveredPlatforms(ps4, game, platforms)?.[0]).toBe('sonyPS5');
    expect(getUncoveredPlatforms(ps4, game, platforms)).not.toContain(
      'playStation'
    );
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

describe('a game found only on RAWG', () => {
  const rollcage = { igdbId: 0, steamAppId: 0, rawgId: 777 };

  it('should have an identity', () => {
    expect(hasGameIdentity(rollcage)).toBe(true);
  });

  it('should match itself and nothing else that has no igdb or steam id', () => {
    expect(isSameGame(rollcage, { ...rollcage })).toBe(true);
    expect(
      isSameGame(rollcage, { igdbId: 0, steamAppId: 0, rawgId: 778 })
    ).toBe(false);
  });

  it('should not match an unidentified game', () => {
    expect(isSameGame(rollcage, { igdbId: 0, steamAppId: 0 })).toBe(false);
    expect(isSameGame({ igdbId: 0 }, { igdbId: 0 })).toBe(false);
  });

  it('should match a Steam game that carries the same RAWG id', () => {
    expect(isSameGame(rollcage, { steamAppId: 5, rawgId: 777 })).toBe(true);
  });

  it('should not let a shared RAWG id override a different Steam or IGDB id', () => {
    expect(
      isSameGame({ steamAppId: 5, rawgId: 777 }, { steamAppId: 6, rawgId: 777 })
    ).toBe(false);
    expect(
      isSameGame({ igdbId: 5, rawgId: 777 }, { igdbId: 6, rawgId: 777 })
    ).toBe(false);
  });

  it('should not match two games that each have another id on RAWG id alone', () => {
    expect(
      isSameGame({ steamAppId: 5, rawgId: 777 }, { igdbId: 9, rawgId: 777 })
    ).toBe(false);
  });

  it('should be in the library when its rawg id is', () => {
    expect(isExistingGame([{ rawgId: 777 }], rollcage)).toBe(true);
    expect(isExistingGame([{ rawgId: 778 }], rollcage)).toBe(false);
  });

  it('should not read as in the library because another game has no ids', () => {
    expect(isExistingGame([{ igdbId: 0, steamAppId: 0 }], rollcage)).toBe(
      false
    );
  });

  it('should be addable on a platform the library does not cover', () => {
    const library = [{ rawgId: 777, platform: 'pc' }];

    expect(isExistingGameOnPlatform(library, rollcage, 'pc')).toBe(true);
    expect(isExistingGameOnPlatform(library, rollcage, 'playStation')).toBe(
      false
    );
    expect(getUncoveredPlatforms(library, rollcage)).not.toContain('pc');
    expect(getUncoveredPlatforms(library, rollcage)).toContain('playStation');
  });
});

describe('getGameRowId', () => {
  it('should keep an igdb id as it is', () => {
    expect(getGameRowId({ igdbId: 1234, steamAppId: 5, rawgId: 9 })).toBe(1234);
  });

  it('should be a distinct value per game when igdbId is 0', () => {
    const ids = [
      getGameRowId({ igdbId: 0, steamAppId: 5 }),
      getGameRowId({ igdbId: 0, steamAppId: 6 }),
      getGameRowId({ igdbId: 0, rawgId: 5 }),
      getGameRowId({ igdbId: 0, rawgId: 6 }),
      getGameRowId({ igdbId: 5 }),
    ];

    expect(new Set(ids).size).toBe(ids.length);
  });

  it('should be null without any id', () => {
    expect(getGameRowId({ igdbId: 0, steamAppId: 0, rawgId: 0 })).toBeNull();
    expect(getGameRowId(null)).toBeNull();
  });
});

describe('findGameByIdentity', () => {
  const items = [
    { igdbId: 0, steamAppId: 0, rawgId: 1, title: 'one' },
    { igdbId: 0, steamAppId: 0, rawgId: 2, title: 'two' },
    { igdbId: 0, steamAppId: 40, rawgId: 0, title: 'steam' },
    { igdbId: 9, steamAppId: 0, rawgId: 0, title: 'igdb' },
  ];

  it('should find a RAWG-only game by its RAWG id, not the first with igdbId 0', () => {
    expect(findGameByIdentity(items, { igdbId: 0, rawgId: 2 })?.title).toBe(
      'two'
    );
  });

  it('should find by steam app id and igdb id', () => {
    expect(findGameByIdentity(items, { steamAppId: 40 })?.title).toBe('steam');
    expect(findGameByIdentity(items, { igdbId: 9 })?.title).toBe('igdb');
  });

  it('should find nothing for an unidentified game', () => {
    expect(
      findGameByIdentity(items, { igdbId: 0, steamAppId: 0, rawgId: 0 })
    ).toBeUndefined();
  });

  it('should find nothing for an unknown id', () => {
    expect(findGameByIdentity(items, { rawgId: 99 })).toBeUndefined();
  });
});

describe('getGameTitleSlug', () => {
  it('should follow the backend order', () => {
    expect(getGameTitleSlug({ steamAppId: 5, igdbId: 9, rawgId: 7 })).toBe('5');
    expect(getGameTitleSlug({ igdbId: 9, rawgId: 7 })).toBe('9');
    expect(getGameTitleSlug({ rawgId: 7 })).toBe('rawg-7');
    expect(getGameTitleSlug({})).toBe('');
  });
});
