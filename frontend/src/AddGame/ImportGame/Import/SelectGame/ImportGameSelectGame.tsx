import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { usePopper } from 'react-popper';
import FormInputButton from 'Components/Form/FormInputButton';
import TextInput from 'Components/Form/TextInput';
import Icon from 'Components/Icon';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Portal from 'Components/Portal';
import { icons, kinds } from 'Helpers/Props';
import getUniqueElememtId from 'Utilities/getUniqueElementId';
import translate from 'Utilities/String/translate';
import ImportGameSearchResultConnector from './ImportGameSearchResultConnector';
import ImportGameTitle from './ImportGameTitle';
import styles from './ImportGameSelectGame.css';

interface SelectedGame {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  title: string;
  year: number;
  studio?: string;
  [key: string]: unknown;
}

interface GameItem {
  igdbId: number;
  steamAppId?: number;
  rawgId?: number;
  title: string;
  year: number;
  studio?: string;
  platforms?: { family?: string }[];
}

interface ImportError {
  responseJSON?: {
    message?: string;
  };
}

interface ImportGameSelectGameProps {
  id: string;
  initialTerm: string;
  selectedGame?: SelectedGame;
  isSuggestion: boolean;
  isExistingGame: boolean;
  platform?: string;
  isFetching: boolean;
  isPopulated: boolean;
  error?: ImportError;
  items: GameItem[];
  isQueued: boolean;
  isLookingUpGame: boolean;
  onSearchInputChange: (term: string) => void;
  onGameSelect: (game: GameItem) => void;
}

function ImportGameSelectGame(props: ImportGameSelectGameProps) {
  const {
    id,
    initialTerm,
    selectedGame,
    isSuggestion,
    isExistingGame,
    platform,
    isFetching,
    isPopulated,
    error,
    items,
    isQueued,
    isLookingUpGame,
    onSearchInputChange,
    onGameSelect,
  } = props;

  const [term, setTerm] = useState(initialTerm);
  const [isOpen, setIsOpen] = useState(false);

  const gameLookupTimeoutRef = useRef<ReturnType<typeof setTimeout> | null>(
    null
  );
  const [referenceElement, setReferenceElement] = useState<HTMLElement | null>(
    null
  );
  const [popperElement, setPopperElement] = useState<HTMLElement | null>(null);
  const buttonIdRef = useRef(getUniqueElememtId());
  const contentIdRef = useRef(getUniqueElememtId());

  const buttonId = buttonIdRef.current;
  const contentId = contentIdRef.current;

  const popperModifiers = useMemo(
    () => [
      {
        name: 'preventOverflow',
        options: {
          boundary: 'clippingParents',
        },
      },
    ],
    []
  );

  const {
    styles: popperStyles,
    attributes,
    update,
  } = usePopper(referenceElement, popperElement, {
    placement: 'bottom',
    modifiers: popperModifiers,
  });

  const updateRef = useRef(update);
  updateRef.current = update;

  useEffect(() => {
    if (updateRef.current && isOpen) {
      updateRef.current();
    }
  }, [isOpen]);

  // Handle click outside to close
  useEffect(() => {
    if (!isOpen) {
      return;
    }

    const handleWindowClick = (event: MouseEvent) => {
      const button = document.getElementById(buttonId);
      const content = document.getElementById(contentId);

      if (!button || !content) {
        return;
      }

      if (
        !button.contains(event.target as Node) &&
        !content.contains(event.target as Node)
      ) {
        setIsOpen(false);
      }
    };

    window.addEventListener('click', handleWindowClick);

    return () => {
      window.removeEventListener('click', handleWindowClick);
    };
  }, [isOpen, buttonId, contentId]);

  const handlePress = useCallback(() => {
    setIsOpen((prev) => !prev);
  }, []);

  const handleSearchInputChange = useCallback(
    ({ value }: { value: string }) => {
      if (gameLookupTimeoutRef.current) {
        clearTimeout(gameLookupTimeoutRef.current);
      }

      setTerm(value);

      gameLookupTimeoutRef.current = setTimeout(() => {
        onSearchInputChange(value);
      }, 200);
    },
    [onSearchInputChange]
  );

  const handleRefreshPress = useCallback(() => {
    onSearchInputChange(term);
  }, [onSearchInputChange, term]);

  const handleGameSelect = useCallback(
    (game: GameItem) => {
      setIsOpen(false);
      onGameSelect(game);
    },
    [onGameSelect]
  );

  const errorMessage =
    error && error.responseJSON && error.responseJSON.message;

  return (
    <>
      <div ref={setReferenceElement} id={buttonId}>
        <Link className={styles.button} component="div" onPress={handlePress}>
          {isLookingUpGame && isQueued && !isPopulated ? (
            <LoadingIndicator className={styles.loading} size={20} />
          ) : null}

          {isPopulated && selectedGame && isExistingGame ? (
            <Icon
              className={styles.warningIcon}
              name={icons.WARNING}
              kind={kinds.WARNING}
            />
          ) : null}

          {isPopulated && selectedGame && isSuggestion && !isExistingGame ? (
            <Icon
              className={styles.warningIcon}
              name={icons.WARNING}
              kind={kinds.WARNING}
              title={translate('ImportGameUncertainMatch')}
            />
          ) : null}

          {isPopulated && selectedGame ? (
            <ImportGameTitle
              title={selectedGame.title}
              year={selectedGame.year}
              studio={selectedGame.studio}
              isExistingGame={isExistingGame}
            />
          ) : null}

          {isPopulated && !selectedGame ? (
            <div className={styles.noMatches}>
              <Icon
                className={styles.warningIcon}
                name={icons.WARNING}
                kind={kinds.WARNING}
              />

              {translate('NoMatchFound')}
            </div>
          ) : null}

          {!isFetching && !!error ? (
            <div>
              <Icon
                className={styles.warningIcon}
                title={errorMessage}
                name={icons.WARNING}
                kind={kinds.WARNING}
              />

              {translate('SearchFailedPleaseTryAgainLater')}
            </div>
          ) : null}

          <div className={styles.dropdownArrowContainer}>
            <Icon name={icons.CARET_DOWN} />
          </div>
        </Link>
      </div>

      {/* Mount the popper only while open: with one select per row, idle
          popper instances (default `hide` modifier) can degenerate into a
          synchronous forceUpdate loop that freezes the page. */}
      <Portal>
        {isOpen ? (
          <div
            ref={setPopperElement}
            id={contentId}
            className={styles.contentContainer}
            style={popperStyles.popper}
            {...attributes.popper}
          >
            <div className={styles.content}>
              <div className={styles.searchContainer}>
                <div className={styles.searchIconContainer}>
                  <Icon name={icons.SEARCH} />
                </div>

                <TextInput
                  className={styles.searchInput}
                  name={`${id}_textInput`}
                  value={term}
                  onChange={handleSearchInputChange}
                />

                <FormInputButton
                  kind={kinds.DEFAULT}
                  canSpin={true}
                  isSpinning={isFetching}
                  onPress={handleRefreshPress}
                >
                  <Icon name={icons.REFRESH} />
                </FormInputButton>
              </div>

              <div className={styles.results}>
                {items.map((item, index) => {
                  return (
                    <ImportGameSearchResultConnector
                      // Steam and RAWG results share `igdbId: 0`, so the id alone
                      // is not a unique React key.
                      key={`${item.steamAppId ?? 0}_${item.igdbId}_${item.rawgId ?? 0}_${index}`}
                      igdbId={item.igdbId}
                      steamAppId={item.steamAppId}
                      rawgId={item.rawgId}
                      game={item}
                      platform={platform}
                      platforms={item.platforms}
                      title={item.title}
                      year={item.year}
                      studio={item.studio}
                      onPress={handleGameSelect}
                    />
                  );
                })}
              </div>
            </div>
          </div>
        ) : null}
      </Portal>
    </>
  );
}

export default ImportGameSelectGame;
