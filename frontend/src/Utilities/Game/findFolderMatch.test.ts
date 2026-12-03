import findFolderMatch from './findFolderMatch';

const game = (title: string, year = 0) => ({ title, year });

describe('findFolderMatch', () => {
  it('should prefer the exact title over the first result', () => {
    const exact = game('Super Mario Galaxy 2', 2010);
    const games = [
      game('Super Mario Galaxy 2 2: Super Mario Galaxy 1', 2022),
      exact,
    ];

    expect(findFolderMatch(games, 'Super Mario Galaxy 2')).toEqual({
      game: exact,
      isSuggestion: false,
    });
  });

  it.each([
    ['Metroid Prime 4 Beyond (2025)', game('Metroid Prime 4: Beyond', 2025)],
    ['Pokemon™ Violet', game('Pokémon Violet', 2022)],
    ['Dead Space (2023)', game('Dead Space (2023)', 2023)],
    ['Cyberpunk 2077', game('Cyberpunk 2077', 2020)],
  ])('should match %s despite punctuation and year', (folder, expected) => {
    expect(findFolderMatch([expected], folder)).toEqual({
      game: expected,
      isSuggestion: false,
    });
  });

  it('should use the folder year to choose between games sharing a title', () => {
    const remake = game('Tomb Raider', 2013);

    expect(
      findFolderMatch([game('Tomb Raider', 1996), remake], 'Tomb Raider (2013)')
    ).toEqual({ game: remake, isSuggestion: false });
  });

  it.each([
    ['Old Drive Windows', game('Drive-By Hero', 2017)],
    ['Tomb Raider (2013)', game('Tomb Raider', 1996)],
  ])('should only suggest a poor match for %s', (folder, suggestion) => {
    expect(findFolderMatch([suggestion], folder)).toEqual({
      game: suggestion,
      isSuggestion: true,
    });
  });
});
