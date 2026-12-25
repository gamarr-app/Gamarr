// The PlatformFamily enum (src/NzbDrone.Core/Games/GamePlatform.cs) as the API
// serializes it. The one list of platforms and their names: the add dialog, the
// edit dialog, the per-platform root folders, the quality profile's preferred
// platforms and every platform label are all read from it, so they can't drift
// apart. A new platform is added here and nowhere else.
export interface PlatformOption {
  key: string;
  value: string;
  // A compact name for places with little room (the poster platform chips).
  shortValue?: string;
}

const platformOptions: PlatformOption[] = [
  { key: 'unknown', value: 'Any' },
  { key: 'pc', value: 'PC (Windows)', shortValue: 'PC' },
  { key: 'linux', value: 'Linux' },
  { key: 'mac', value: 'macOS', shortValue: 'Mac' },
  { key: 'playStation', value: 'PlayStation', shortValue: 'PS' },
  { key: 'sonyPS5', value: 'Sony PlayStation 5', shortValue: 'PS5' },
  { key: 'sonyPS4', value: 'Sony PlayStation 4', shortValue: 'PS4' },
  { key: 'sonyPS3', value: 'Sony PlayStation 3' },
  { key: 'sonyPSP', value: 'Sony PSP' },
  { key: 'sonyPSVita', value: 'Sony PlayStation Vita' },
  { key: 'xbox', value: 'Xbox' },
  { key: 'nintendo', value: 'Nintendo' },
  { key: 'nintendoSwitch', value: 'Nintendo Switch' },
  { key: 'nintendoSwitch2', value: 'Nintendo Switch 2' },
  { key: 'nintendoWiiU', value: 'Nintendo Wii U' },
  { key: 'nintendoWii', value: 'Nintendo Wii' },
  { key: 'nintendo3DS', value: 'Nintendo 3DS' },
  { key: 'nintendoDSi', value: 'Nintendo DSi' },
  { key: 'nintendoDS', value: 'Nintendo DS' },
  { key: 'nintendoGBA', value: 'Nintendo Game Boy Advance' },
  { key: 'nintendoGBC', value: 'Nintendo Game Boy Color' },
  { key: 'nintendoGB', value: 'Nintendo Game Boy' },
  { key: 'nintendoNES', value: 'Nintendo Entertainment System' },
  { key: 'nintendoSNES', value: 'Super Nintendo Entertainment System' },
  { key: 'nintendoN64', value: 'Nintendo 64' },
  { key: 'nintendoFDS', value: 'Family Computer Disk System' },
  { key: 'nintendoVirtualBoy', value: 'Virtual Boy' },
  { key: 'nintendoPokemonMini', value: 'Pokemon Mini' },
];

/**
 * True for a platform that names something. 'unknown' (and nothing at all) is
 * "any platform", which is not a platform an entry can be told apart by.
 */
export const isPlatformed = (platform?: string): platform is string =>
  !!platform && platform !== 'unknown';

const isPS4OrPS5 = (platform: string) =>
  platform === 'sonyPS4' || platform === 'sonyPS5';

/**
 * Whether two library entries of one title would be the same copy of it: a
 * PlayStation entry stands for a PS4 or a PS5 one, which were recorded as plain
 * PlayStation before they had platforms of their own. Mirrors
 * GamePlatform.IsSameLibraryPlatform on the backend.
 */
export function isSameLibraryPlatform(first?: string, second?: string) {
  return (
    first === second ||
    (first === 'playStation' && !!second && isPS4OrPS5(second)) ||
    (second === 'playStation' && !!first && isPS4OrPS5(first))
  );
}

/**
 * The other platform whose root folder holds this one's games when it has none
 * of its own: the PlayStation folder, for PS4 and PS5 only. Mirrors
 * PlatformRootFolderService.GetDefaultRootFolderPath on the backend.
 */
export function getFallbackFolderPlatform(platform: string) {
  return isPS4OrPS5(platform) ? 'playStation' : undefined;
}

/**
 * The single family a set of platforms unambiguously belongs to, or undefined
 * when it names none or spans more than one (PS4 with PS5 is PlayStation).
 * Mirrors
 * GamePlatform.UnambiguousFamily on the backend, which is what an add without
 * an explicit platform ends up with.
 */
export function findUnambiguousPlatform(
  platforms: { family?: string }[] | undefined
): string | undefined {
  const families = [
    ...new Set((platforms ?? []).map((p) => p.family).filter(isPlatformed)),
  ];

  if (families.length <= 1) {
    return families[0];
  }

  return families.every((f) => isSameLibraryPlatform('playStation', f))
    ? 'playStation'
    : undefined;
}

/** findUnambiguousPlatform, as 'unknown' (any platform) when there isn't one. */
export function getUnambiguousPlatform(
  platforms: { family?: string }[] | undefined
) {
  return findUnambiguousPlatform(platforms) ?? 'unknown';
}

export default platformOptions;
