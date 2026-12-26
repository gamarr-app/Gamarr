import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { createSelector } from 'reselect';
import AppState from 'App/State/AppState';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormGroup from 'Components/Form/FormGroup';
import FormInputButton from 'Components/Form/FormInputButton';
import FormInputGroup from 'Components/Form/FormInputGroup';
import FormLabel from 'Components/Form/FormLabel';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import useModalOpenState from 'Helpers/Hooks/useModalOpenState';
import { inputTypes, kinds, sizes } from 'Helpers/Props';
import { clearPendingChanges } from 'Store/Actions/baseActions';
import {
  fetchNamingExamples,
  fetchNamingSettings,
  setNamingSettingsValue,
} from 'Store/Actions/settingsActions';
import createSettingsSectionSelector from 'Store/Selectors/createSettingsSectionSelector';
import { InputChanged } from 'typings/inputs';
import NamingConfig from 'typings/Settings/NamingConfig';
import translate from 'Utilities/String/translate';
import ComponentFormatFields, {
  FormatComponent,
} from './ComponentFormatFields';
import NamingModal from './NamingModal';
import RenameProfileField from './RenameProfileField';
import styles from './Naming.css';

const SECTION = 'naming';

function createNamingSelector() {
  return createSelector(
    (state: AppState) => state.settings.namingExamples,
    createSettingsSectionSelector(SECTION),
    (namingExamples, sectionSettings) => {
      return {
        examples: namingExamples.item,
        examplesPopulated: namingExamples.isPopulated,
        ...sectionSettings,
      };
    }
  );
}

interface NamingModalOptions {
  name: keyof Pick<
    NamingConfig,
    | 'standardGameFormat'
    | 'gameFolderFormat'
    | 'updateFileFormat'
    | 'dlcFileFormat'
  >;
  game?: boolean;
  component?: FormatComponent;
  additional?: boolean;
}

function Naming() {
  const {
    isFetching,
    error,
    settings,
    hasSettings,
    examples,
    examplesPopulated,
    validationErrors,
    validationWarnings,
  } = useSelector(useMemo(() => createNamingSelector(), []));

  const dispatch = useDispatch();

  const [isNamingModalOpen, setNamingModalOpen, setNamingModalClosed] =
    useModalOpenState(false);
  const [namingModalOptions, setNamingModalOptions] =
    useState<NamingModalOptions | null>(null);
  const namingExampleTimeout = useRef<ReturnType<typeof setTimeout>>(undefined);

  useEffect(() => {
    dispatch(fetchNamingSettings());
    dispatch(fetchNamingExamples());

    return () => {
      dispatch(clearPendingChanges({ section: 'settings.naming' }));
    };
  }, [dispatch]);

  const handleInputChange = useCallback(
    (change: InputChanged) => {
      dispatch(setNamingSettingsValue(change));

      if (namingExampleTimeout.current) {
        clearTimeout(namingExampleTimeout.current);
      }

      namingExampleTimeout.current = setTimeout(() => {
        dispatch(fetchNamingExamples());
      }, 1000);
    },
    [dispatch]
  );

  const onStandardNamingModalOpenClick = useCallback(() => {
    setNamingModalOpen();

    setNamingModalOptions({
      name: 'standardGameFormat',
      game: true,
      additional: true,
    });
  }, [setNamingModalOpen, setNamingModalOptions]);

  const onComponentNamingModalOpenClick = useCallback(
    (component: FormatComponent) => {
      setNamingModalOpen();

      setNamingModalOptions({
        name: `${component}FileFormat` as const,
        game: true,
        component,
        additional: true,
      });
    },
    [setNamingModalOpen, setNamingModalOptions]
  );

  const onGameFolderNamingModalOpenClick = useCallback(() => {
    setNamingModalOpen();

    setNamingModalOptions({
      name: 'gameFolderFormat',
    });
  }, [setNamingModalOpen, setNamingModalOptions]);

  const renameGames = hasSettings && settings.renameGames.value;
  const replaceIllegalCharacters =
    hasSettings && settings.replaceIllegalCharacters.value;

  const colonReplacementOptions = [
    { key: 'delete', value: translate('Delete') },
    { key: 'dash', value: translate('ReplaceWithDash') },
    { key: 'spaceDash', value: translate('ReplaceWithSpaceDash') },
    { key: 'spaceDashSpace', value: translate('ReplaceWithSpaceDashSpace') },
    {
      key: 'smart',
      value: translate('SmartReplace'),
      hint: translate('SmartReplaceHint'),
    },
  ];

  const standardGameFormatHelpTexts = [];
  const standardGameFormatErrors = [];
  const gameFolderFormatHelpTexts = [];
  const gameFolderFormatErrors = [];

  if (examplesPopulated) {
    if (examples.gameExample) {
      standardGameFormatHelpTexts.push(
        `${translate('Game')}: ${examples.gameExample}`
      );
    } else {
      standardGameFormatErrors.push({
        message: translate('GameInvalidFormat'),
      });
    }

    if (examples.gameFolderExample) {
      gameFolderFormatHelpTexts.push(
        `${translate('Example')}: ${examples.gameFolderExample}`
      );
    } else {
      gameFolderFormatErrors.push({ message: translate('InvalidFormat') });
    }
  }

  return (
    <FieldSet legend={translate('GameNaming')}>
      {isFetching ? <LoadingIndicator /> : null}

      {!isFetching && error ? (
        <Alert kind={kinds.DANGER}>
          {translate('NamingSettingsLoadError')}
        </Alert>
      ) : null}

      {hasSettings && !isFetching && !error ? (
        <Form
          validationErrors={validationErrors}
          validationWarnings={validationWarnings}
        >
          <FormGroup size={sizes.MEDIUM}>
            <FormLabel>{translate('RenameGames')}</FormLabel>

            <FormInputGroup
              type={inputTypes.CHECK}
              name="renameGames"
              helpText={translate('RenameGamesHelpText')}
              onChange={handleInputChange}
              {...settings.renameGames}
            />
          </FormGroup>

          <RenameProfileField
            renameProfile={settings.renameProfile}
            onInputChange={handleInputChange}
          />

          <FormGroup size={sizes.MEDIUM}>
            <FormLabel>{translate('ReplaceIllegalCharacters')}</FormLabel>

            <FormInputGroup
              type={inputTypes.CHECK}
              name="replaceIllegalCharacters"
              helpText={translate('ReplaceIllegalCharactersHelpText')}
              onChange={handleInputChange}
              {...settings.replaceIllegalCharacters}
            />
          </FormGroup>

          {replaceIllegalCharacters ? (
            <FormGroup size={sizes.MEDIUM}>
              <FormLabel>{translate('ColonReplacement')}</FormLabel>

              <FormInputGroup
                type={inputTypes.SELECT}
                name="colonReplacementFormat"
                values={colonReplacementOptions}
                helpText={translate('ColonReplacementFormatHelpText')}
                onChange={handleInputChange}
                {...settings.colonReplacementFormat}
              />
            </FormGroup>
          ) : null}

          {renameGames ? (
            <FormGroup size={sizes.LARGE}>
              <FormLabel>{translate('StandardGameFormat')}</FormLabel>

              <FormInputGroup
                inputClassName={styles.namingInput}
                type={inputTypes.TEXT}
                name="standardGameFormat"
                buttons={
                  <FormInputButton onPress={onStandardNamingModalOpenClick}>
                    ?
                  </FormInputButton>
                }
                onChange={handleInputChange}
                {...settings.standardGameFormat}
                helpTexts={standardGameFormatHelpTexts}
                errors={[
                  ...standardGameFormatErrors,
                  ...settings.standardGameFormat.errors,
                ]}
              />
            </FormGroup>
          ) : null}

          {/* The No-Intro and Ownfoil profiles name files from the catalog /
              title id, so these only apply to the Gamarr profile. */}
          {renameGames && settings.renameProfile.value === 'gamarr' ? (
            <ComponentFormatFields
              settings={settings}
              examples={examplesPopulated ? examples : undefined}
              onInputChange={handleInputChange}
              onNamingModalPress={onComponentNamingModalOpenClick}
            />
          ) : null}

          <FormGroup size={sizes.MEDIUM}>
            <FormLabel>{translate('GameFolderFormat')}</FormLabel>

            <FormInputGroup
              inputClassName={styles.namingInput}
              type={inputTypes.TEXT}
              name="gameFolderFormat"
              buttons={
                <FormInputButton onPress={onGameFolderNamingModalOpenClick}>
                  ?
                </FormInputButton>
              }
              onChange={handleInputChange}
              {...settings.gameFolderFormat}
              helpTexts={[
                translate('GameFolderFormatHelpText'),
                ...gameFolderFormatHelpTexts,
              ]}
              helpTextWarning={translate(
                'GameFolderFormatHelpTextDeprecatedWarning'
              )}
              errors={[
                ...gameFolderFormatErrors,
                ...settings.gameFolderFormat.errors,
              ]}
            />
          </FormGroup>

          {namingModalOptions ? (
            <NamingModal
              isOpen={isNamingModalOpen}
              {...namingModalOptions}
              value={settings[namingModalOptions.name].value}
              onInputChange={handleInputChange}
              onModalClose={setNamingModalClosed}
            />
          ) : null}
        </Form>
      ) : null}
    </FieldSet>
  );
}

export default Naming;
