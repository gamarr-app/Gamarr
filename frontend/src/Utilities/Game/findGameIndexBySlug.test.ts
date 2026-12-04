import findGameIndexBySlug from './findGameIndexBySlug';

const games = [
  { titleSlug: '12456200-pc' },
  { titleSlug: '1245620-pc' },
  { titleSlug: '1245620-playstation' },
  { titleSlug: '620' },
];

describe('findGameIndexBySlug', () => {
  it('should find the exact entry', () => {
    expect(findGameIndexBySlug(games, '1245620-playstation')).toBe(2);
    expect(findGameIndexBySlug(games, '620')).toBe(3);
  });

  it('should open the first entry of a title when the platform is missing', () => {
    expect(findGameIndexBySlug(games, '1245620')).toBe(1);
  });

  it('should not match another title or a missing slug', () => {
    expect(findGameIndexBySlug(games, '12456')).toBe(-1);
    expect(findGameIndexBySlug(games, '1245620-xbox')).toBe(-1);
    expect(findGameIndexBySlug(games, undefined)).toBe(-1);
  });
});
