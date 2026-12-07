import { ExtendedKeyboardEvent } from 'mousetrap';
import {
  FormEvent,
  KeyboardEvent,
  SyntheticEvent,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import Autosuggest from 'react-autosuggest';
import { useDispatch, useSelector } from 'react-redux';
import { useNavigate } from 'react-router';
import { createSelector } from 'reselect';
import { useDebouncedCallback } from 'use-debounce';
import { Tag } from 'App/State/TagsAppState';
import Icon from 'Components/Icon';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Game from 'Game/Game';
import useKeyboardShortcuts from 'Helpers/Hooks/useKeyboardShortcuts';
import { icons, messageTypes } from 'Helpers/Props';
import { hideMessage, showMessage } from 'Store/Actions/appActions';
import createAllGamesSelector from 'Store/Selectors/createAllGamesSelector';
import createDeepEqualSelector from 'Store/Selectors/createDeepEqualSelector';
import createTagsSelector from 'Store/Selectors/createTagsSelector';
import translate from 'Utilities/String/translate';
import GameSearchResult from './GameSearchResult';
import styles from './GameSearchInput.css';

const ADD_NEW_TYPE = 'addNew';
const WORKER_ERROR_MESSAGE_ID = 'gameSearchWorkerUnavailable';

interface Match {
  key: string;
  refIndex: number;
}

interface AddNewGameSuggestion {
  type: 'addNew';
  title: string;
}

export interface SuggestedGame extends Pick<
  Game,
  | 'title'
  | 'year'
  | 'titleSlug'
  | 'sortTitle'
  | 'images'
  | 'alternateTitles'
  | 'steamAppId'
  | 'igdbId'
> {
  firstCharacter: string;
  tags: Tag[];
}

export interface GameSuggestion {
  title: string;
  indices: number[];
  item: SuggestedGame;
  matches: Match[];
  refIndex: number;
}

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

interface Section {
  title: string;
  loading?: boolean;
  suggestions: GameSuggestion[] | AddNewGameSuggestion[];
}

function createUnoptimizedSelector() {
  return createSelector(
    createAllGamesSelector(),
    createTagsSelector(),
    (allGames, allTags) => {
      return allGames.map((game): SuggestedGame => {
        const {
          title,
          year,
          titleSlug,
          sortTitle,
          images,
          alternateTitles = [],
          steamAppId,
          igdbId,
          tags = [],
        } = game;

        return {
          title,
          year,
          titleSlug,
          sortTitle,
          images,
          alternateTitles,
          steamAppId,
          igdbId,
          firstCharacter: title.charAt(0).toLowerCase(),
          tags: tags.reduce<Tag[]>((acc, id) => {
            const matchingTag = allTags.find((tag) => tag.id === id);

            if (matchingTag) {
              acc.push(matchingTag);
            }

            return acc;
          }, []),
        };
      });
    }
  );
}

function createGamesSelector() {
  return createDeepEqualSelector(createUnoptimizedSelector(), (games) => games);
}

function GameSearchInput() {
  const games = useSelector(useMemo(() => createGamesSelector(), []));
  const dispatch = useDispatch();
  const navigate = useNavigate();
  const { bindShortcut, unbindShortcut } = useKeyboardShortcuts();

  const [value, setValue] = useState('');
  const [requestLoading, setRequestLoading] = useState(false);
  const [suggestions, setSuggestions] = useState<GameSuggestion[]>([]);

  const autosuggestRef = useRef<Autosuggest>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const worker = useRef<Worker | null>(null);
  const isLoading = useRef(false);
  const requestValue = useRef<string | null>(null);

  const suggestionGroups = useMemo(() => {
    const result: Section[] = [];

    if (suggestions.length || isLoading.current) {
      result.push({
        title: translate('ExistingGames'),
        loading: isLoading.current,
        suggestions,
      });
    }

    result.push({
      title: translate('AddNewGame'),
      suggestions: [
        {
          type: ADD_NEW_TYPE,
          title: value,
        },
      ],
    });

    return result;
  }, [suggestions, value]);

  const handleSuggestionsReceived = useCallback(
    (message: MessageEvent<FuseWorkerResponse>) => {
      const { value, suggestions } = message.data;

      if (!isLoading.current) {
        requestValue.current = null;
        setRequestLoading(false);
      } else if (value === requestValue.current) {
        setSuggestions(suggestions);
        requestValue.current = null;
        setRequestLoading(false);
        isLoading.current = false;
        // setLoading(false);
      } else {
        setSuggestions(suggestions);
        setRequestLoading(true);

        // A newer request came in while the worker was busy; search for it.
        // Guard against re-dispatching the value we just got back so a
        // mismatch can never become an infinite worker round-trip.
        const pendingValue = requestValue.current;

        if (pendingValue && pendingValue !== value) {
          worker.current?.postMessage({
            value: pendingValue,
          } satisfies FuseWorkerRequest);
        }
      }
    },
    []
  );

  const handleWorkerError = useCallback(
    (error: ErrorEvent) => {
      // If the worker dies mid-search the pending request will never resolve;
      // clear the loading state so the spinner doesn't stick around forever.
      console.error('Game search worker error', error.message, error);
      requestValue.current = null;
      isLoading.current = false;
      setRequestLoading(false);
      setSuggestions([]);

      // The worker failing is otherwise a silent dead end for the user:
      // autosuggest just stops responding with no visible signal. Surface it
      // through the app's existing transient-message queue (the same one
      // command throttling uses) instead of only logging to the console.
      dispatch(
        showMessage({
          id: WORKER_ERROR_MESSAGE_ID,
          name: WORKER_ERROR_MESSAGE_ID,
          message: translate('GameSearchAutosuggestUnavailable'),
          type: messageTypes.WARNING,
          hideAfter: 10,
        })
      );
    },
    [dispatch]
  );

  const requestSuggestions = useDebouncedCallback((value: string) => {
    if (!isLoading.current) {
      return;
    }

    requestValue.current = value;
    setRequestLoading(true);

    if (!requestLoading) {
      worker.current?.postMessage({ value } satisfies FuseWorkerRequest);
    }
  }, 250);

  const reset = useCallback(() => {
    setValue('');
    setSuggestions([]);
    // setLoading(false);
    isLoading.current = false;
  }, []);

  const focusInput = useCallback((event: ExtendedKeyboardEvent) => {
    event.preventDefault();
    inputRef.current?.focus();
  }, []);

  // react-autosuggest keeps `highlightedSectionIndex` in its own state and
  // doesn't reset it when the section list shrinks, so it can ask us for a
  // section that no longer exists (e.g. the existing-games section disappears
  // once a search returns nothing while the add-new section is highlighted).
  // Both lookups have to tolerate the miss: the library null-checks the
  // suggestion it gets back, but it crashes if we throw first.
  const getSectionSuggestions = useCallback((section?: Section) => {
    return section?.suggestions ?? [];
  }, []);

  const renderSectionTitle = useCallback((section: Section) => {
    return (
      <div className={styles.sectionTitle}>
        {section.title}

        {section.loading && (
          <LoadingIndicator
            className={styles.loading}
            rippleClassName={styles.ripple}
            size={20}
          />
        )}
      </div>
    );
  }, []);

  const getSuggestionValue = useCallback(
    (suggestion?: { title: string }) => {
      return suggestion?.title ?? value;
    },
    [value]
  );

  const renderSuggestion = useCallback(
    (
      item: AddNewGameSuggestion | GameSuggestion,
      { query }: { query: string }
    ) => {
      if ('type' in item) {
        return (
          <div className={styles.addNewGameSuggestion}>
            {translate('SearchForQuery', { query })}
          </div>
        );
      }

      const match = item.matches[0] ?? { key: '', refIndex: -1 };

      return <GameSearchResult {...item.item} match={match} />;
    },
    []
  );

  const handleChange = useCallback(
    (
      _event: FormEvent<HTMLElement>,
      {
        newValue,
        method,
      }: {
        newValue: string;
        method: 'down' | 'up' | 'escape' | 'enter' | 'click' | 'type';
      }
    ) => {
      if (method === 'up' || method === 'down') {
        return;
      }

      setValue(newValue);
    },
    []
  );

  const handleKeyDown = useCallback(
    (event: KeyboardEvent<HTMLElement>) => {
      if (event.shiftKey || event.altKey || event.ctrlKey) {
        return;
      }

      if (event.key === 'Escape') {
        reset();
        return;
      }

      if (event.key !== 'Tab' && event.key !== 'Enter') {
        return;
      }

      if (!autosuggestRef.current) {
        return;
      }

      const { highlightedSectionIndex, highlightedSuggestionIndex } =
        autosuggestRef.current.state;

      if (!suggestions.length || highlightedSectionIndex) {
        navigate(`/add/new?term=${encodeURIComponent(value)}`);

        inputRef.current?.blur();
        reset();

        return;
      }

      // If a suggestion is not selected go to the first game,
      // otherwise go to the selected game.

      const selectedSuggestion =
        highlightedSuggestionIndex == null
          ? suggestions[0]
          : suggestions[highlightedSuggestionIndex];

      if (!selectedSuggestion) {
        return;
      }

      navigate(`/game/${selectedSuggestion.item.titleSlug}`);

      inputRef.current?.blur();
      reset();
    },
    [value, suggestions, navigate, reset]
  );

  const handleBlur = useCallback(() => {
    reset();
  }, [reset]);

  const handleSuggestionsFetchRequested = useCallback(
    ({ value }: { value: string }) => {
      isLoading.current = true;

      requestSuggestions(value);
    },
    [requestSuggestions]
  );

  const handleSuggestionsClearRequested = useCallback(() => {
    setSuggestions([]);
    isLoading.current = false;
  }, []);

  const handleSuggestionSelected = useCallback(
    (
      _event: SyntheticEvent,
      { suggestion }: { suggestion: GameSuggestion | AddNewGameSuggestion }
    ) => {
      if ('type' in suggestion) {
        navigate(`/add/new?term=${encodeURIComponent(value)}`);
      } else {
        setValue('');
        navigate(`/game/${suggestion.item.titleSlug}`);
      }
    },
    [value, navigate]
  );

  const inputProps = {
    ref: inputRef,
    className: styles.input,
    name: 'gameSearch',
    value,
    placeholder: translate('Search'),
    autoComplete: 'off',
    spellCheck: false,
    onChange: handleChange,
    onKeyDown: handleKeyDown,
    onBlur: handleBlur,
  };

  const theme = {
    container: styles.container,
    containerOpen: styles.containerOpen,
    suggestionsContainer: styles.gameContainer,
    suggestionsList: styles.list,
    suggestion: styles.listItem,
    suggestionHighlighted: styles.highlighted,
  };

  useEffect(() => {
    worker.current = new Worker(new URL('./fuse.worker.ts', import.meta.url));

    return () => {
      if (worker.current) {
        worker.current.terminate();
        worker.current = null;
      }

      dispatch(hideMessage({ id: WORKER_ERROR_MESSAGE_ID }));
    };
  }, [dispatch]);

  // Declared after the effect that creates the worker so that the first run
  // (and the re-run after a StrictMode remount) posts to the live worker.
  useEffect(() => {
    worker.current?.postMessage({ games } satisfies FuseWorkerRequest);
  }, [games]);

  useEffect(() => {
    worker.current?.addEventListener(
      'message',
      handleSuggestionsReceived,
      false
    );
    worker.current?.addEventListener('error', handleWorkerError, false);

    return () => {
      if (worker.current) {
        worker.current.removeEventListener(
          'message',
          handleSuggestionsReceived,
          false
        );
        worker.current.removeEventListener('error', handleWorkerError, false);
      }
    };
  }, [handleSuggestionsReceived, handleWorkerError]);

  useEffect(() => {
    bindShortcut('focusGameSearchInput', focusInput);

    return () => {
      unbindShortcut('focusGameSearchInput');
    };
  }, [bindShortcut, unbindShortcut, focusInput]);

  return (
    <div className={styles.wrapper}>
      <Icon name={icons.SEARCH} />

      <Autosuggest
        ref={autosuggestRef}
        inputProps={inputProps}
        theme={theme}
        focusInputOnSuggestionClick={false}
        multiSection={true}
        suggestions={suggestionGroups}
        getSectionSuggestions={getSectionSuggestions}
        renderSectionTitle={renderSectionTitle}
        getSuggestionValue={getSuggestionValue}
        renderSuggestion={renderSuggestion}
        onSuggestionSelected={handleSuggestionSelected}
        onSuggestionsFetchRequested={handleSuggestionsFetchRequested}
        onSuggestionsClearRequested={handleSuggestionsClearRequested}
      />
    </div>
  );
}

export default GameSearchInput;
