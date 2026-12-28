import type { GameSuggestion, SuggestedGame } from './GameSearchInput';

// Message contracts for fuse.worker.ts. Typing both directions keeps the
// main thread and the worker in sync: a payload that isn't a plain
// { value: string } or { games } (e.g. accidentally passing a ref object) is
// now a compile error rather than a runtime infinite loop.
//
// The game list is posted once whenever it changes, and the worker keeps it
// (and the Fuse index built from it) between searches. Sending it with every
// search structured-cloned the whole library on each keystroke.
export type FuseWorkerRequest = { value: string } | { games: SuggestedGame[] };

export interface FuseWorkerResponse {
  value: string;
  suggestions: GameSuggestion[];
}
