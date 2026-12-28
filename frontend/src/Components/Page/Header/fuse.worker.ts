import Fuse from 'fuse.js';
import type {
  FuseWorkerRequest,
  FuseWorkerResponse,
} from './fuseWorkerMessages';
import type { GameSuggestion, SuggestedGame } from './GameSearchInput';

const fuseOptions = {
  shouldSort: true,
  includeMatches: true,
  ignoreLocation: true,
  threshold: 0.3,
  minMatchCharLength: 1,
  keys: ['title', 'alternateTitles.title', 'igdbId', 'tags.label'],
};

let games: SuggestedGame[] = [];
let fuse: Fuse<SuggestedGame> | null = null;

function getSuggestions(value: string) {
  const limit = 10;
  let suggestions = [];

  if (value.length === 1) {
    for (let i = 0; i < games.length; i++) {
      const m = games[i];
      if (m && m.firstCharacter === value.toLowerCase()) {
        suggestions.push({
          item: m,
          indices: [[0, 0]],
          matches: [
            {
              value: m.title,
              key: 'title',
            },
          ],
          refIndex: 0,
        });
        if (suggestions.length > limit) {
          break;
        }
      }
    }
  } else {
    fuse ??= new Fuse(games, fuseOptions);
    suggestions = fuse.search(value, { limit });
  }

  // Fuse results and the single-character shortcut both expose the fields the
  // UI reads (item, matches); cast to the consumer contract at the boundary.
  return suggestions as unknown as GameSuggestion[];
}

onmessage = function (e: MessageEvent<FuseWorkerRequest>) {
  if (!e) {
    return;
  }

  if ('games' in e.data) {
    games = e.data.games;
    fuse = null;
    return;
  }

  const { value } = e.data;

  const suggestions = getSuggestions(value);

  const results: FuseWorkerResponse = {
    value,
    suggestions,
  };

  self.postMessage(results);
};
