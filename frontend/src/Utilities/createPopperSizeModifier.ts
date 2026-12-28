interface SizeModifierState {
  rects: {
    reference: { x: number; y: number; width: number; height: number };
  };
  placement: string;
  styles: { popper: Record<string, string> };
}

// Radarr sizes its poppers with popper.js 1 modifiers. This runs the same
// function under popper.js 2, so that its body can stay Radarr's: it is given
// the version 1 shape of the data, and the pixel sizes it sets are written back.
function createPopperSizeModifier(
  name: string,
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  computeSize: (data: any) => void
) {
  return {
    name,
    enabled: true,
    phase: 'beforeWrite' as const,
    requires: ['computeStyles'],
    fn: ({ state }: { state: SizeModifierState }) => {
      const { x, y, width, height } = state.rects.reference;
      const styles: Record<string, number> = {};

      computeSize({
        placement: state.placement,
        offsets: {
          reference: {
            top: y,
            right: x + width,
            bottom: y + height,
            left: x,
            width,
          },
        },
        styles,
      });

      Object.entries(styles).forEach(([property, pixels]) => {
        state.styles.popper[property] = `${pixels}px`;
      });
    },
  };
}

export default createPopperSizeModifier;
