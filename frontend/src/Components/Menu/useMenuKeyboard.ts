import React, { useCallback, useEffect, useRef } from 'react';

// Keyboard support for Menu: Escape closes it and returns focus to its button,
// and the arrow, Home and End keys move between its items.
function useMenuKeyboard(
  menuButtonId: string,
  isMenuOpen: boolean,
  setIsMenuOpen: (isOpen: boolean) => void
) {
  const shouldRestoreFocus = useRef(false);

  const focusMenuButton = useCallback(() => {
    if (document.activeElement !== document.body) {
      return;
    }

    document
      .getElementById(menuButtonId)
      ?.querySelector<HTMLElement>('button, a[href]')
      ?.focus();
  }, [menuButtonId]);

  useEffect(() => {
    if (!isMenuOpen && shouldRestoreFocus.current) {
      shouldRestoreFocus.current = false;
      const focusTimeout = window.setTimeout(focusMenuButton, 100);

      return () => window.clearTimeout(focusTimeout);
    }

    return undefined;
  }, [focusMenuButton, isMenuOpen]);

  const handleWindowKeyDown = useCallback(
    (event: KeyboardEvent) => {
      if (event.key !== 'Escape') {
        return;
      }

      shouldRestoreFocus.current = true;
      setIsMenuOpen(false);
    },
    [setIsMenuOpen]
  );

  const handleMenuKeyDown = useCallback(
    (event: React.KeyboardEvent<HTMLDivElement>) => {
      if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) {
        return;
      }

      const items = Array.from(
        event.currentTarget.querySelectorAll<HTMLElement>(
          '[role^="menuitem"]:not(:disabled):not([aria-disabled="true"])'
        )
      );

      if (!items.length) {
        return;
      }

      event.preventDefault();

      const currentIndex = items.indexOf(document.activeElement as HTMLElement);
      let nextIndex = currentIndex;

      if (event.key === 'Home') {
        nextIndex = 0;
      } else if (event.key === 'End') {
        nextIndex = items.length - 1;
      } else if (event.key === 'ArrowDown') {
        nextIndex = currentIndex < items.length - 1 ? currentIndex + 1 : 0;
      } else {
        nextIndex = currentIndex > 0 ? currentIndex - 1 : items.length - 1;
      }

      items[nextIndex]?.focus();
    },
    []
  );

  return { handleWindowKeyDown, handleMenuKeyDown };
}

export default useMenuKeyboard;
