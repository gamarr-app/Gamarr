import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import FormGroup from 'Components/Form/FormGroup';
import FormInputGroup from 'Components/Form/FormInputGroup';
import FormLabel from 'Components/Form/FormLabel';
import useShowAdvancedSettings from 'Helpers/Hooks/useShowAdvancedSettings';
import { inputTypes, kinds, sizes } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import { PendingSection } from 'typings/pending';
import MediaManagement from 'typings/Settings/MediaManagement';
import translate from 'Utilities/String/translate';

interface VirusScanningSettingsProps {
  settings: PendingSection<MediaManagement>;
  onInputChange: (change: InputChanged) => void;
}

function VirusScanningSettings({
  settings,
  onInputChange,
}: VirusScanningSettingsProps) {
  const showAdvancedSettings = useShowAdvancedSettings();

  return (
    <FieldSet legend={translate('VirusScanning')}>
      {settings.detectedVirusScannerPath?.value ? (
        <Alert kind={kinds.SUCCESS}>
          {translate('VirusScannerDetected', {
            path: settings.detectedVirusScannerPath.value,
          })}
        </Alert>
      ) : (
        <Alert kind={kinds.WARNING}>
          {translate('VirusScannerNotDetected')}
        </Alert>
      )}

      <FormGroup size={sizes.MEDIUM}>
        <FormLabel>{translate('EnableVirusScanning')}</FormLabel>

        <FormInputGroup
          type={inputTypes.CHECK}
          name="virusScanEnabled"
          helpText={translate('EnableVirusScanningHelpText')}
          onChange={onInputChange}
          {...settings.virusScanEnabled}
        />
      </FormGroup>

      {settings.virusScanEnabled?.value ? (
        <>
          <FormGroup advancedSettings={showAdvancedSettings} isAdvanced={true}>
            <FormLabel>{translate('VirusScannerPath')}</FormLabel>

            <FormInputGroup
              type={inputTypes.PATH}
              includeFiles={true}
              name="virusScannerPath"
              helpText={translate('VirusScannerPathHelpText')}
              onChange={onInputChange}
              {...settings.virusScannerPath}
            />
          </FormGroup>

          <FormGroup advancedSettings={showAdvancedSettings} isAdvanced={true}>
            <FormLabel>{translate('VirusScannerArguments')}</FormLabel>

            <FormInputGroup
              type={inputTypes.TEXT}
              name="virusScannerArguments"
              helpText={translate('VirusScannerArgumentsHelpText')}
              onChange={onInputChange}
              {...settings.virusScannerArguments}
            />
          </FormGroup>

          <FormGroup size={sizes.MEDIUM}>
            <FormLabel>{translate('QuarantineInfectedFiles')}</FormLabel>

            <FormInputGroup
              type={inputTypes.CHECK}
              name="quarantineInfectedFiles"
              helpText={translate('QuarantineInfectedFilesHelpText')}
              onChange={onInputChange}
              {...settings.quarantineInfectedFiles}
            />
          </FormGroup>

          {settings.quarantineInfectedFiles?.value ? (
            <FormGroup>
              <FormLabel>{translate('QuarantineFolder')}</FormLabel>

              <FormInputGroup
                type={inputTypes.PATH}
                includeFiles={false}
                name="quarantineFolder"
                helpText={translate('QuarantineFolderHelpText')}
                onChange={onInputChange}
                {...settings.quarantineFolder}
              />
            </FormGroup>
          ) : null}
        </>
      ) : null}
    </FieldSet>
  );
}

export default VirusScanningSettings;
