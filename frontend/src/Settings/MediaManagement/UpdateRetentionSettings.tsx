import FormGroup from 'Components/Form/FormGroup';
import FormInputGroup from 'Components/Form/FormInputGroup';
import FormLabel from 'Components/Form/FormLabel';
import useShowAdvancedSettings from 'Helpers/Hooks/useShowAdvancedSettings';
import { inputTypes, sizes } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import { PendingSection } from 'typings/pending';
import MediaManagement from 'typings/Settings/MediaManagement';
import translate from 'Utilities/String/translate';

interface UpdateRetentionSettingsProps {
  settings: PendingSection<MediaManagement>;
  onInputChange: (change: InputChanged) => void;
}

function UpdateRetentionSettings({
  settings,
  onInputChange,
}: UpdateRetentionSettingsProps) {
  const showAdvancedSettings = useShowAdvancedSettings();

  return (
    <>
      <FormGroup
        advancedSettings={showAdvancedSettings}
        isAdvanced={true}
        size={sizes.MEDIUM}
      >
        <FormLabel>{translate('UpdateRetentionCount')}</FormLabel>

        <FormInputGroup
          type={inputTypes.NUMBER}
          name="updateRetentionCount"
          min={0}
          helpText={translate('UpdateRetentionCountHelpText')}
          onChange={onInputChange}
          {...settings.updateRetentionCount}
        />
      </FormGroup>

      <FormGroup
        advancedSettings={showAdvancedSettings}
        isAdvanced={true}
        size={sizes.MEDIUM}
      >
        <FormLabel>{translate('UpdateRetentionKeepOnePerMajor')}</FormLabel>

        <FormInputGroup
          type={inputTypes.CHECK}
          name="updateRetentionKeepOnePerMajor"
          helpText={translate('UpdateRetentionKeepOnePerMajorHelpText')}
          onChange={onInputChange}
          {...settings.updateRetentionKeepOnePerMajor}
        />
      </FormGroup>
    </>
  );
}

export default UpdateRetentionSettings;
