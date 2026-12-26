import { useCallback } from 'react';
import FormGroup from 'Components/Form/FormGroup';
import FormInputButton from 'Components/Form/FormInputButton';
import FormInputGroup from 'Components/Form/FormInputGroup';
import FormLabel from 'Components/Form/FormLabel';
import { inputTypes, sizes } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import { PendingSection } from 'typings/pending';
import NamingConfig from 'typings/Settings/NamingConfig';
import NamingExample from 'typings/Settings/NamingExample';
import translate from 'Utilities/String/translate';
import styles from './Naming.css';

export type FormatComponent = 'update' | 'dlc';

interface ComponentFormatFieldProps {
  component: FormatComponent;
  label: string;
  helpText: string;
  example: string | undefined;
  settings: PendingSection<NamingConfig>;
  onInputChange: (change: InputChanged) => void;
  onNamingModalPress: (component: FormatComponent) => void;
}

function ComponentFormatField({
  component,
  label,
  helpText,
  example,
  settings,
  onInputChange,
  onNamingModalPress,
}: ComponentFormatFieldProps) {
  const handleNamingModalPress = useCallback(() => {
    onNamingModalPress(component);
  }, [component, onNamingModalPress]);

  const name = `${component}FileFormat` as const;
  const helpTexts = [helpText];

  if (example) {
    helpTexts.push(`${translate('Example')}: ${example}`);
  }

  return (
    <FormGroup size={sizes.LARGE}>
      <FormLabel>{label}</FormLabel>

      <FormInputGroup
        inputClassName={styles.namingInput}
        type={inputTypes.TEXT}
        name={name}
        buttons={
          <FormInputButton onPress={handleNamingModalPress}>?</FormInputButton>
        }
        onChange={onInputChange}
        {...settings[name]}
        helpTexts={helpTexts}
      />
    </FormGroup>
  );
}

interface ComponentFormatFieldsProps {
  settings: PendingSection<NamingConfig>;
  examples: NamingExample | undefined;
  onInputChange: (change: InputChanged) => void;
  onNamingModalPress: (component: FormatComponent) => void;
}

// The file name formats for updates and DLC, which only games have.
function ComponentFormatFields({
  settings,
  examples,
  onInputChange,
  onNamingModalPress,
}: ComponentFormatFieldsProps) {
  return (
    <>
      <ComponentFormatField
        component="update"
        label={translate('UpdateFileFormat')}
        helpText={translate('UpdateFileFormatHelpText')}
        example={examples?.updateExample}
        settings={settings}
        onInputChange={onInputChange}
        onNamingModalPress={onNamingModalPress}
      />

      <ComponentFormatField
        component="dlc"
        label={translate('DlcFileFormat')}
        helpText={translate('DlcFileFormatHelpText')}
        example={examples?.dlcExample}
        settings={settings}
        onInputChange={onInputChange}
        onNamingModalPress={onNamingModalPress}
      />
    </>
  );
}

export default ComponentFormatFields;
