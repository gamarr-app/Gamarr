import platformOptions from 'Game/platformOptions';
import translate from 'Utilities/String/translate';

// A library entry is one title on one platform, so two entries can share a
// title and year; the platform is what tells them apart where one is picked.
export default function platformLabel(platform: string | undefined): string {
  if (!platform || platform === 'unknown') {
    return translate('AnyPlatform');
  }

  return (
    platformOptions.find((p) => p.key === platform)?.value ??
    platform.charAt(0).toUpperCase() + platform.slice(1)
  );
}
