import sharedPlatformOptions from 'Game/platformOptions';

// The preferred platforms a quality profile can name: every platform the
// library knows (Game/platformOptions) except "any", in that list's order. The
// API serializes PlatformFamily as camelCase enum names (not numbers), so the
// option keys are those names or the saved values never match an option and
// the selection appears to be lost.
export const platformOptions = sharedPlatformOptions
  .filter((option) => option.key !== 'unknown')
  .map((option, index) => ({
    key: option.key,
    value: option.value,
    order: index + 1,
  }));
