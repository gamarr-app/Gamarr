import FormGroup from 'Components/Form/FormGroup';
import FormInputGroup from 'Components/Form/FormInputGroup';
import FormLabel from 'Components/Form/FormLabel';
import { inputTypes, sizes } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import { PendingSection } from 'typings/pending';
import NamingConfig from 'typings/Settings/NamingConfig';
import translate from 'Utilities/String/translate';

interface RenameProfileFieldProps {
  renameProfile: PendingSection<NamingConfig>['renameProfile'];
  onInputChange: (change: InputChanged) => void;
}

function RenameProfileField({
  renameProfile,
  onInputChange,
}: RenameProfileFieldProps) {
  const renameProfileOptions = [
    { key: 'gamarr', value: translate('RenameProfileGamarr') },
    {
      key: 'noIntroPreserveById',
      value: translate('RenameProfileNoIntroPreserveById'),
    },
    {
      key: 'noIntroCanonical',
      value: translate('RenameProfileNoIntroCanonical'),
    },
    {
      key: 'switchOwnfoil',
      value: translate('RenameProfileSwitchOwnfoil'),
    },
  ];

  return (
    <FormGroup size={sizes.MEDIUM}>
      <FormLabel>{translate('RenameProfile')}</FormLabel>

      <FormInputGroup
        type={inputTypes.SELECT}
        name="renameProfile"
        values={renameProfileOptions}
        helpText={translate('RenameProfileHelpText')}
        onChange={onInputChange}
        {...renameProfile}
      />
    </FormGroup>
  );
}

export default RenameProfileField;
