import { cloneDeep, isEmpty } from 'lodash';
import { Error } from 'App/State/AppSectionState';
import Field from 'typings/Field';
import {
  Failure,
  Pending,
  PendingField,
  PendingSection,
  ValidationError,
  ValidationFailure,
  ValidationWarning,
} from 'typings/pending';
import getErrorMessage from 'Utilities/Object/getErrorMessage';

interface ValidationFailures {
  errors: ValidationError[];
  warnings: ValidationWarning[];
}

function getValidationFailures(saveError?: Error): ValidationFailures {
  if (!saveError || saveError.status !== 400) {
    return {
      errors: [],
      warnings: [],
    };
  }

  // A 400 does not guarantee a validation-failure body: a reverse proxy or a
  // request rejected before it reached our controllers answers with an HTML
  // page or nothing at all, leaving responseJSON undefined.
  if (!Array.isArray(saveError.responseJSON)) {
    const errorMessage = getErrorMessage(saveError);

    // Checks made past the controller's validator answer with one message and
    // no property name, so it belongs to the form rather than to a field.
    return {
      errors: errorMessage
        ? [
            {
              isWarning: false,
              propertyName: '',
              errorMessage,
              severity: 'error',
            },
          ]
        : [],
      warnings: [],
    };
  }

  return cloneDeep(saveError.responseJSON as ValidationFailure[]).reduce(
    (acc: ValidationFailures, failure: ValidationFailure) => {
      if (failure.isWarning) {
        acc.warnings.push(failure as ValidationWarning);
      } else {
        acc.errors.push(failure as ValidationError);
      }

      return acc;
    },
    {
      errors: [],
      warnings: [],
    }
  );
}

function getFailures(failures: ValidationFailure[], key: string) {
  const result = [];

  for (let i = failures.length - 1; i >= 0; i--) {
    // safe: i is always within [0, failures.length) given the loop bounds
    const failure = failures[i]!;

    if (failure.propertyName.toLowerCase() === key.toLowerCase()) {
      result.unshift(mapFailure(failure));

      failures.splice(i, 1);
    }
  }

  return result;
}

function mapFailure(failure: ValidationFailure): Failure {
  return {
    errorMessage: failure.errorMessage,
    infoLink: failure.infoLink,
    detailedDescription: failure.detailedDescription,
  };
}

// eslint-disable-next-line @typescript-eslint/no-explicit-any -- Settings objects have dynamic keys from the API
export type ModelBaseSetting = Record<string, any>;

function selectSettings<T extends ModelBaseSetting>(
  item: T,
  pendingChanges?: Partial<ModelBaseSetting>,
  saveError?: Error
) {
  const { errors, warnings } = getValidationFailures(saveError);

  // Merge all settings from the item along with pending
  // changes to ensure any settings that were not included
  // with the item are included.
  const allSettings = Object.assign({}, item, pendingChanges);

  const settings = Object.keys(allSettings).reduce(
    (acc: PendingSection<T>, key) => {
      if (key === 'fields') {
        return acc;
      }

      // Return a flattened value
      if (key === 'implementationName') {
        acc.implementationName = item[key];

        return acc;
      }

      const setting: Pending<T> = {
        value: item[key],
        pending: false,
        errors: getFailures(errors, key),
        warnings: getFailures(warnings, key),
      };

      if (pendingChanges?.hasOwnProperty(key)) {
        setting.previousValue = setting.value;
        setting.value = pendingChanges[key];
        setting.pending = true;
      }

      (acc as Record<string, Pending<T>>)[key] = setting;
      return acc;
    },
    {} as PendingSection<T>
  );

  if ('fields' in item) {
    const fields =
      (item.fields as Field[]).reduce((acc: PendingField<T>[], f) => {
        const field: PendingField<T> = Object.assign(
          { pending: false, errors: [], warnings: [] },
          f
        );

        if (pendingChanges && 'fields' in pendingChanges) {
          const pendingChangesFields =
            // eslint-disable-next-line @typescript-eslint/no-explicit-any -- Fields have dynamic structure from API
            pendingChanges.fields as Record<string, any>;

          if (pendingChangesFields.hasOwnProperty(field.name)) {
            field.previousValue = field.value;
            field.value = pendingChangesFields[field.name];
            field.pending = true;
          }
        }

        field.errors = getFailures(errors, field.name);
        field.warnings = getFailures(warnings, field.name);

        acc.push(field);
        return acc;
      }, []) ?? [];

    if (fields.length) {
      settings.fields = fields;
    }
  }

  const validationErrors = errors;
  const validationWarnings = warnings;

  return {
    settings,
    validationErrors,
    validationWarnings,
    hasPendingChanges: !isEmpty(pendingChanges),
    hasSettings: !isEmpty(settings),
    pendingChanges,
  };
}

export default selectSettings;
