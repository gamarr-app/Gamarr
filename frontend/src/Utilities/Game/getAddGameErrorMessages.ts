import translate from 'Utilities/String/translate';

interface AddGameError {
  status?: number;
  message?: string;
  responseJSON?: unknown;
}

interface UnshownFailure {
  errorMessage?: string;
}

function getResponseMessage(responseJSON: unknown): string | undefined {
  if (
    responseJSON &&
    typeof responseJSON === 'object' &&
    'message' in responseJSON &&
    typeof responseJSON.message === 'string' &&
    responseJSON.message
  ) {
    return responseJSON.message;
  }

  return undefined;
}

/**
 * What to tell the user when adding a game failed, so that pressing Add never
 * appears to do nothing.
 *
 * `unshownFailures` are the validation failures no form field displayed (the
 * server names the failed property: `IgdbId` for a duplicate, `RawgId` for an
 * id RAWG does not know). A validation failure a field already shows is not
 * repeated here.
 */
export default function getAddGameErrorMessages(
  addError: unknown,
  unshownFailures: UnshownFailure[] = []
): string[] {
  if (!addError) {
    return [];
  }

  const messages = unshownFailures
    .map((failure) => failure.errorMessage)
    .filter((message): message is string => !!message);

  if (messages.length) {
    return messages;
  }

  const error = addError as AddGameError;

  // A list of validation failures that fields already display
  if (Array.isArray(error.responseJSON)) {
    return [];
  }

  const message = error.message || getResponseMessage(error.responseJSON);

  return [message || translate('AddGameFailed')];
}
