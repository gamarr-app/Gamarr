interface MatchCandidate {
  title?: string;
  originalTitle?: string;
  year?: number;
}

interface FolderMatch<T> {
  game?: T;
  isSuggestion: boolean;
}

const trailingYear = /\s*[([](\d{4})[)\]]\s*$/;

function normalizeTitle(title = '') {
  return title
    .replace(trailingYear, '')
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .replace(/&/g, 'and')
    .toLowerCase()
    .replace(/[^\p{L}\p{N}]/gu, '');
}

/**
 * The lookup result a folder most likely holds. Search results are not ordered
 * by how well they fit, so the first one is only a suggestion: a match is
 * certain when the title is the folder's name, and the year agrees if the
 * folder has one.
 */
export default function findFolderMatch<T extends MatchCandidate>(
  games: T[],
  folder: string
): FolderMatch<T> {
  const name = normalizeTitle(folder);
  const year = Number(trailingYear.exec(folder)?.[1] ?? 0);

  const sameTitle = name
    ? games.filter((game) =>
        [game.title, game.originalTitle].some(
          (title) => normalizeTitle(title) === name
        )
      )
    : [];

  // Release years differ by one between sources and regions.
  const match = year
    ? (sameTitle.find((game) => game.year === year) ??
      sameTitle.find((game) => game.year && Math.abs(game.year - year) === 1) ??
      sameTitle.find((game) => !game.year))
    : sameTitle[0];

  return match
    ? { game: match, isSuggestion: false }
    : { game: sameTitle[0] ?? games[0], isSuggestion: true };
}
