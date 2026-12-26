import Label, { LabelProps } from 'Components/Label';
import { kinds } from 'Helpers/Props';

const componentKinds: Record<string, LabelProps['kind']> = {
  base: kinds.INFO,
  update: kinds.SUCCESS,
  dlc: kinds.PRIMARY,
  noIntroRetailRom: kinds.INFO,
  noIntroMultiboot: kinds.SUCCESS,
  noIntroVideo: kinds.PRIMARY,
  noIntroBios: kinds.WARNING,
  noIntroRomhackOrUnverified: kinds.DANGER,
  file: kinds.DEFAULT,
};

const componentLabels: Record<string, string> = {
  base: 'BASE',
  update: 'UPDATE',
  dlc: 'DLC',
  noIntroRetailRom: 'REGIONAL VARIANT',
  noIntroMultiboot: 'RELEASE VARIANT',
  noIntroVideo: 'VIDEO',
  noIntroBios: 'BIOS',
  noIntroRomhackOrUnverified: 'UNVERIFIED',
  file: 'FILE',
};

const fallbackComponentLabels: Record<string, string> = {
  nointroretailrom: 'REGIONAL VARIANT',
  nointromultiboot: 'RELEASE VARIANT',
  nointrovideo: 'VIDEO',
  nointrobios: 'BIOS',
  nointroromhackorunverified: 'UNVERIFIED',
};

interface ComponentTypeLabelProps {
  componentType: string;
  unknownKind: LabelProps['kind'];
}

function ComponentTypeLabel({
  componentType,
  unknownKind,
}: ComponentTypeLabelProps) {
  return (
    <Label kind={componentKinds[componentType] ?? unknownKind}>
      {componentLabels[componentType] ??
        fallbackComponentLabels[componentType.toLowerCase()] ??
        componentType}
    </Label>
  );
}

export default ComponentTypeLabel;
