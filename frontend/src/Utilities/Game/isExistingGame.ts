import platformOptions from 'Game/platformOptions';

/**
 * Identity helpers for comparing a game against the library.
 *
 * Gamarr's primary metadata source is Steam, and a Steam-sourced search result
 * never carries an IGDB id (`SteamStoreProxy.MapSearchItem` leaves `IgdbId` at
 * its default), so `igdbId` is `0` on every lookup row unless IGDB credentials
 * are configured *and* the titles match. Comparing games on `igdbId` alone
 * therefore makes every unidentified game look like every other unidentified
 * game. Always go through these helpers instead.
 */

export interface GameIdentity {
  steamAppId?: number;
  igdbId?: number;
}

export interface PlatformIdentity extends GameIdentity {
  platform?: string;
}

export interface PlatformFamilyHolder {
  family?: string;
}

const isPlatformed = (platform?: string): platform is string =>
  !!platform && platform !== 'unknown';

/**
 * True when the game carries an id we can actually compare on. A game with
 * neither id is "unidentified" and must never be treated as equal to anything.
 */
export function hasGameIdentity(game?: GameIdentity | null): boolean {
  if (!game) {
    return false;
  }

  return (
    (!!game.steamAppId && game.steamAppId > 0) ||
    (!!game.igdbId && game.igdbId > 0)
  );
}

/**
 * True when both games carry the same id. Steam app id is the primary
 * identifier; IGDB id is only consulted when neither side has a Steam app id,
 * so a Steam match is never second-guessed by a zeroed IGDB id.
 */
export function isSameGame(a?: GameIdentity | null, b?: GameIdentity | null) {
  if (!a || !b) {
    return false;
  }

  if (a.steamAppId && a.steamAppId > 0 && b.steamAppId && b.steamAppId > 0) {
    return a.steamAppId === b.steamAppId;
  }

  if (a.igdbId && a.igdbId > 0 && b.igdbId && b.igdbId > 0) {
    return a.igdbId === b.igdbId;
  }

  return false;
}

/**
 * True when `game` is already in the library. An unidentified game is never
 * considered existing — otherwise the Library Import page disables every row.
 */
export default function isExistingGame(
  games: GameIdentity[],
  game?: GameIdentity | null
): boolean {
  if (!hasGameIdentity(game)) {
    return false;
  }

  return games.some((libraryGame) => isSameGame(libraryGame, game));
}

/**
 * Like `isExistingGame`, but aware that the same title may be in the library
 * once per platform (it can be added once per platform, see GameExistsValidator
 * on the backend). A library row only counts as the game when it covers the
 * platform being added:
 *
 * - `platform` given: a row for that platform.
 * - otherwise, when the result lists the platforms it ships on: rows covering
 *   every one of those platforms. A multi-platform title stays addable while
 *   one of its platforms is still missing.
 * - otherwise any row for the title, as before.
 *
 * A legacy platform-agnostic (`unknown`) row covers none of the specific
 * platforms, matching GameExistsValidator on the backend: a platformed add is
 * not blocked by it (the upgrade path for legacy libraries), only a
 * platform-agnostic add is.
 */
export function isExistingGameOnPlatform(
  games: PlatformIdentity[],
  game?: GameIdentity | null,
  platform?: string,
  platforms?: PlatformFamilyHolder[]
): boolean {
  if (!hasGameIdentity(game)) {
    return false;
  }

  const matches = games.filter((libraryGame) => isSameGame(libraryGame, game));

  if (!matches.length) {
    return false;
  }

  if (isPlatformed(platform)) {
    return matches.some((m) => m.platform === platform);
  }

  const wanted = new Set(
    (platforms ?? []).map((p) => p.family).filter(isPlatformed)
  );

  if (!wanted.size) {
    return true;
  }

  return [...wanted].every((family) =>
    matches.some((m) => m.platform === family)
  );
}

/**
 * The platform a path belongs to according to the platform root folder
 * mappings: the deepest mapping whose folder contains it. Mirrors
 * PlatformRootFolderService.GetPlatformForPath; the catch-all `unknown`
 * mapping never assigns a platform.
 */
export function getPlatformForPath(
  platformRootFolders: { platform: string; path: string }[],
  path?: string
): string | undefined {
  if (!path) {
    return undefined;
  }

  const normalize = (p: string) =>
    p.replace(/\\/g, '/').replace(/\/+$/, '').toLowerCase();
  const target = normalize(path);

  const match = platformRootFolders
    .filter((m) => isPlatformed(m.platform) && !!m.path)
    .map((m) => ({ platform: m.platform, folder: normalize(m.path) }))
    .filter((m) => target === m.folder || target.startsWith(`${m.folder}/`))
    .sort((a, b) => b.folder.length - a.folder.length)[0];

  return match?.platform;
}

/**
 * True when two folders in one import request are the same library entry,
 * mirroring AddGameService.EnsureNotBatchDuplicate: the same title on the same
 * platform, or either copy not tied to a platform.
 */
export function isSameImport(a: PlatformIdentity, b: PlatformIdentity) {
  return (
    isSameGame(a, b) &&
    (!isPlatformed(a.platform) ||
      !isPlatformed(b.platform) ||
      a.platform === b.platform)
  );
}

/**
 * The platforms a title can still be added for, or `null` when it isn't in the
 * library at all and the choice is unrestricted. Adding a platform that is
 * already present is rejected as a duplicate.
 *
 * The platforms the metadata names come first, but the others stay on offer:
 * Steam only knows about PC releases, so its list says nothing about consoles.
 */
export function getUncoveredPlatforms(
  games: PlatformIdentity[],
  game?: GameIdentity | null,
  platforms?: PlatformFamilyHolder[]
): string[] | null {
  if (!hasGameIdentity(game)) {
    return null;
  }

  const matches = games.filter((libraryGame) => isSameGame(libraryGame, game));

  if (!matches.length) {
    return null;
  }

  const families = new Set([
    ...(platforms ?? []).map((p) => p.family),
    ...platformOptions.map((o) => o.key),
  ]);

  return [...families]
    .filter(isPlatformed)
    .filter((family) => !matches.some((m) => m.platform === family));
}

/**
 * The platform an imported folder will be added as, mirroring
 * AddGameService: the platform root folder the path sits under, else the one
 * platform the metadata unambiguously names. `undefined` means a
 * platform-agnostic add, which collides with any copy of the title.
 */
export function getImportPlatform(
  platformRootFolders: { platform: string; path: string }[],
  path?: string,
  game?: { platforms?: PlatformFamilyHolder[] } | null
): string | undefined {
  const fromPath = getPlatformForPath(platformRootFolders, path);

  if (fromPath) {
    return fromPath;
  }

  const families = [
    ...new Set(
      (game?.platforms ?? []).map((p) => p.family).filter(isPlatformed)
    ),
  ];

  return families.length === 1 ? families[0] : undefined;
}
