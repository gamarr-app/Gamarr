interface GameWithSlug {
  titleSlug: string;
}

/**
 * The index of the game a details link points at, or -1. A library entry tied
 * to a platform has the platform in its slug (`1245620-pc`), but links built
 * from metadata alone (Discover, Collections) and links saved before the
 * platform was set only have the title's id. Those open the first entry of that
 * title.
 */
export default function findGameIndexBySlug(
  games: GameWithSlug[],
  titleSlug?: string
) {
  if (!titleSlug) {
    return -1;
  }

  const exact = games.findIndex((game) => game.titleSlug === titleSlug);

  if (exact !== -1) {
    return exact;
  }

  return games.findIndex((game) => game.titleSlug.startsWith(`${titleSlug}-`));
}
