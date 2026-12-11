import platformOptions from 'Game/platformOptions';
import translate from 'Utilities/String/translate';

// A library entry is one title on one platform, so two entries can share a
// title and year; the platform is what tells them apart where one is picked.
// `short` asks for the compact name where there is little room.
export default function platformLabel(
  platform: string | undefined,
  short = false
): string {
  if (!platform || platform === 'unknown') {
    return translate('AnyPlatform');
  }

  const option = platformOptions.find((p) => p.key === platform);

  return (
    (short ? option?.shortValue : undefined) ??
    option?.value ??
    platform.charAt(0).toUpperCase() + platform.slice(1)
  );
}
