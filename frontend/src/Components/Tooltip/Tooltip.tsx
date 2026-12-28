import { Placement } from '@popperjs/core';
import classNames from 'classnames';
import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import { usePopper } from 'react-popper';
import Portal from 'Components/Portal';
import { kinds, tooltipPositions } from 'Helpers/Props';
import { Kind } from 'Helpers/Props/kinds';
import dimensions from 'Styles/Variables/dimensions';
import { isMobile as isMobileUtil } from 'Utilities/browser';
import createPopperSizeModifier from 'Utilities/createPopperSizeModifier';
import styles from './Tooltip.css';

export interface TooltipProps {
  className?: string;
  bodyClassName?: string;
  anchor: React.ReactNode;
  tooltip: string | React.ReactNode;
  kind?: Extract<Kind, keyof typeof styles>;
  position?: (typeof tooltipPositions.all)[number];
  canFlip?: boolean;
}
function Tooltip(props: TooltipProps) {
  const {
    className,
    bodyClassName = styles.body,
    anchor,
    tooltip,
    kind = kinds.DEFAULT,
    position = tooltipPositions.TOP,
    canFlip = false,
  } = props;

  const closeTimeout = useRef<ReturnType<typeof setTimeout>>(undefined);
  const updater = useRef<(() => void) | null>(null);
  const [referenceElement, setReferenceElement] = useState<HTMLElement | null>(
    null
  );
  const [popperElement, setPopperElement] = useState<HTMLElement | null>(null);
  const [arrowElement, setArrowElement] = useState<HTMLElement | null>(null);
  const [isOpen, setIsOpen] = useState(false);

  const handleClick = useCallback(() => {
    if (!isMobileUtil()) {
      return;
    }

    setIsOpen((isOpen) => {
      return !isOpen;
    });
  }, [setIsOpen]);

  const handleMouseEnterAnchor = useCallback(() => {
    // Mobile will fire mouse enter and click events rapidly,
    // this causes the tooltip not to open on the first press.
    // Ignore the mouse enter event on mobile.

    if (isMobileUtil()) {
      return;
    }

    if (closeTimeout.current) {
      clearTimeout(closeTimeout.current);
    }

    setIsOpen(true);
  }, [setIsOpen]);

  const handleMouseEnterTooltip = useCallback(() => {
    if (closeTimeout.current) {
      clearTimeout(closeTimeout.current);
    }

    setIsOpen(true);
  }, [setIsOpen]);

  const handleMouseLeave = useCallback(() => {
    // Still listen for mouse leave on mobile to allow clicks outside to close the tooltip.

    clearTimeout(closeTimeout.current);
    closeTimeout.current = setTimeout(() => {
      setIsOpen(false);
    }, 100);
  }, [setIsOpen]);

  const maxWidth = useMemo(() => {
    const windowWidth = window.innerWidth;

    if (windowWidth >= parseInt(dimensions.breakpointLarge)) {
      return 800;
    } else if (windowWidth >= parseInt(dimensions.breakpointMedium)) {
      return 650;
    } else if (windowWidth >= parseInt(dimensions.breakpointSmall)) {
      return 500;
    }

    return 450;
  }, []);

  const computeMaxSize = useCallback(
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    (data: any) => {
      const { top, right, bottom, left } = data.offsets.reference;

      const windowWidth = window.innerWidth;
      const windowHeight = window.innerHeight;

      if (/^top/.test(data.placement)) {
        data.styles.maxHeight = top - 20;
      } else if (/^bottom/.test(data.placement)) {
        data.styles.maxHeight = windowHeight - bottom - 20;
      } else if (/^right/.test(data.placement)) {
        data.styles.maxWidth = Math.min(maxWidth, windowWidth - right - 20);
        data.styles.maxHeight = top - 20;
      } else {
        data.styles.maxWidth = Math.min(maxWidth, left - 20);
        data.styles.maxHeight = top - 20;
      }

      return data;
    },
    [maxWidth]
  );

  const popperModifiers = useMemo(
    () => [
      {
        name: 'arrow',
        options: {
          element: arrowElement,
        },
      },
      {
        name: 'eventListeners',
        enabled: false,
      },
      createPopperSizeModifier('computeMaxSize', computeMaxSize),
      {
        name: 'preventOverflow',
        options: {
          escapeWithReference: false,
        },
      },
      {
        name: 'flip',
        enabled: canFlip,
      },
    ],
    [arrowElement, computeMaxSize, canFlip]
  );

  const {
    styles: popperStyles,
    attributes,
    update,
  } = usePopper(referenceElement, popperElement, {
    placement: position as Placement,
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    modifiers: popperModifiers as any,
  });

  updater.current = update as (() => void) | null;

  useEffect(() => {
    if (updater.current && isOpen) {
      updater.current();
    }
  }, [isOpen]);

  useEffect(() => {
    return () => {
      if (closeTimeout.current) {
        clearTimeout(closeTimeout.current);
      }
    };
  }, []);

  const popperPlacement = attributes.popper?.['data-popper-placement']
    ? (attributes.popper['data-popper-placement'] as string).split('-')[0]
    : position;
  const vertical = popperPlacement === 'top' || popperPlacement === 'bottom';

  return (
    <>
      <span
        ref={setReferenceElement as unknown as React.Ref<HTMLSpanElement>}
        className={className}
        onClick={handleClick}
        onMouseEnter={handleMouseEnterAnchor}
        onMouseLeave={handleMouseLeave}
      >
        {anchor}
      </span>

      <Portal>
        <div
          ref={setPopperElement}
          className={classNames(
            styles.tooltipContainer,
            vertical ? styles.verticalContainer : styles.horizontalContainer
          )}
          style={popperStyles.popper}
          {...attributes.popper}
          onMouseEnter={handleMouseEnterTooltip}
          onMouseLeave={handleMouseLeave}
        >
          <div
            ref={setArrowElement as unknown as React.Ref<HTMLDivElement>}
            className={
              isOpen
                ? classNames(
                    styles.arrow,
                    styles[kind],
                    styles[popperPlacement as keyof typeof styles]
                  )
                : styles.arrowDisabled
            }
            style={popperStyles.arrow}
          />
          {isOpen ? (
            <div className={classNames(styles.tooltip, styles[kind])}>
              <div className={bodyClassName}>{tooltip}</div>
            </div>
          ) : null}
        </div>
      </Portal>
    </>
  );
}

export default Tooltip;
