import { useCallback, useEffect, useMemo, useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormGroup from 'Components/Form/FormGroup';
import FormInputGroup from 'Components/Form/FormInputGroup';
import FormLabel from 'Components/Form/FormLabel';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import { inputTypes, kinds } from 'Helpers/Props';
import { clearPendingChanges } from 'Store/Actions/baseActions';
import {
  fetchMetadataOptions,
  saveMetadataOptions,
  setMetadataOptionsValue,
} from 'Store/Actions/settingsActions';
import createSettingsSectionSelector from 'Store/Selectors/createSettingsSectionSelector';
import { InputChanged } from 'typings/inputs';
import {
  OnChildStateChange,
  SetChildSave,
} from 'typings/Settings/SettingsState';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import translate from 'Utilities/String/translate';

const SECTION = 'metadataOptions';

export const certificationCountryOptions = [
  { key: 'us', value: 'United States' },
  { key: 'au', value: 'Australia' },
  { key: 'br', value: 'Brazil' },
  { key: 'ca', value: 'Canada' },
  { key: 'fr', value: 'France' },
  { key: 'de', value: 'Germany' },
  { key: 'gb', value: 'Great Britain' },
  { key: 'in', value: 'India' },
  { key: 'ie', value: 'Ireland' },
  { key: 'it', value: 'Italy' },
  { key: 'nz', value: 'New Zealand' },
  { key: 'ro', value: 'Romania' },
  { key: 'es', value: 'Spain' },
];

interface MetadataOptionsProps {
  setChildSave: SetChildSave;
  onChildStateChange: OnChildStateChange;
}

interface NoIntroCatalogSourceStatus {
  id: number;
  name: string;
  catalogVersion?: string;
  lastSuccessfulSync?: string;
  lastAttemptedSync?: string;
  lastSyncError?: string;
  entryCount: number;
}

interface NoIntroCatalogStatus {
  sources: NoIntroCatalogSourceStatus[];
}

function fetchNoIntroCatalogStatus() {
  return createAjaxRequest({
    url: '/romcatalog/status',
    dataType: 'json',
  }).request;
}

function MetadataOptions({
  setChildSave,
  onChildStateChange,
}: MetadataOptionsProps) {
  const dispatch = useDispatch();
  const [noIntroStatus, setNoIntroStatus] =
    useState<NoIntroCatalogStatus | null>(null);
  const [noIntroStatusError, setNoIntroStatusError] = useState<string | null>(
    null
  );
  const {
    isFetching,
    isPopulated,
    isSaving,
    error,
    settings,
    hasSettings,
    hasPendingChanges,
    validationErrors,
    validationWarnings,
  } = useSelector(useMemo(() => createSettingsSectionSelector(SECTION), []));

  const handleInputChange = useCallback(
    (change: InputChanged) => {
      dispatch(setMetadataOptionsValue(change));
    },
    [dispatch]
  );

  useEffect(() => {
    dispatch(fetchMetadataOptions());
    setChildSave(() => dispatch(saveMetadataOptions()));
  }, [dispatch, setChildSave]);

  useEffect(() => {
    fetchNoIntroCatalogStatus()
      .done(setNoIntroStatus)
      .fail((error: unknown) => {
        if (error instanceof Error) {
          setNoIntroStatusError(error.message);
          return;
        }

        setNoIntroStatusError('Unable to load No-Intro catalog status');
      });
  }, []);

  useEffect(() => {
    onChildStateChange({
      isSaving,
      hasPendingChanges,
    });
  }, [hasPendingChanges, isSaving, onChildStateChange]);

  useEffect(() => {
    return () => {
      dispatch(clearPendingChanges({ section: `settings.${SECTION}` }));
    };
  }, [dispatch]);

  return (
    <FieldSet legend={translate('Options')}>
      {isFetching ? <LoadingIndicator /> : null}

      {!isFetching && error ? (
        <Alert kind={kinds.DANGER}>
          {translate('UnableToLoadMetadataOptions')}
        </Alert>
      ) : null}

      {hasSettings && isPopulated && !error ? (
        <Form
          validationErrors={validationErrors}
          validationWarnings={validationWarnings}
        >
          <FormGroup>
            <FormLabel>{translate('CertificationCountry')}</FormLabel>

            <FormInputGroup
              type={inputTypes.SELECT}
              name="certificationCountry"
              values={certificationCountryOptions}
              helpText={translate('CertificationCountryHelpText')}
              onChange={handleInputChange}
              {...settings.certificationCountry}
            />
          </FormGroup>

          <FormGroup>
            <FormLabel>IGDB Client ID</FormLabel>

            <FormInputGroup
              type={inputTypes.TEXT}
              name="igdbClientId"
              helpText="Client ID from IGDB/Twitch Developer Portal. Enables better cover art for DLC and expansions."
              helpTextWarning="Get credentials at https://api-docs.igdb.com/"
              onChange={handleInputChange}
              {...settings.igdbClientId}
            />
          </FormGroup>

          <FormGroup>
            <FormLabel>IGDB Client Secret</FormLabel>

            <FormInputGroup
              type={inputTypes.PASSWORD}
              name="igdbClientSecret"
              helpText="Client Secret from IGDB/Twitch Developer Portal"
              onChange={handleInputChange}
              {...settings.igdbClientSecret}
            />
          </FormGroup>

          <FormGroup>
            <FormLabel>RAWG API Key</FormLabel>

            <FormInputGroup
              type={inputTypes.PASSWORD}
              name="rawgApiKey"
              helpText="API key from RAWG.io. Provides additional game metadata and cover art."
              helpTextWarning="Get a free key at https://rawg.io/apidocs"
              onChange={handleInputChange}
              {...settings.rawgApiKey}
            />
          </FormGroup>

          {noIntroStatusError ? (
            <FormGroup>
              <FormLabel>No-Intro DB</FormLabel>

              <div>{noIntroStatusError}</div>
            </FormGroup>
          ) : null}

          {noIntroStatus ? (
            <FormGroup>
              <FormLabel>No-Intro DB</FormLabel>

              <div>
                {noIntroStatus.sources.map((source) => {
                  const version = source.catalogVersion ?? 'unknown version';
                  const synced = source.lastSuccessfulSync
                    ? `synced ${new Date(source.lastSuccessfulSync).toLocaleString()}`
                    : 'never synced';
                  const status = `${source.name}: ${version}, ${source.entryCount} entries, ${synced}`;

                  return (
                    <div key={source.id}>
                      {source.lastSyncError
                        ? `${status} (${source.lastSyncError})`
                        : status}
                    </div>
                  );
                })}
              </div>
            </FormGroup>
          ) : null}
        </Form>
      ) : null}
    </FieldSet>
  );
}

export default MetadataOptions;
