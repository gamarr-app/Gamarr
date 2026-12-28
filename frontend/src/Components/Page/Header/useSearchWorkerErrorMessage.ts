import { useCallback, useEffect } from 'react';
import { Dispatch } from 'redux';
import { messageTypes } from 'Helpers/Props';
import { hideMessage, showMessage } from 'Store/Actions/appActions';
import translate from 'Utilities/String/translate';

const WORKER_ERROR_MESSAGE_ID = 'gameSearchWorkerUnavailable';

// The search worker failing is otherwise a silent dead end for the user:
// autosuggest just stops responding with no visible signal. The returned
// function surfaces it through the app's existing transient-message queue (the
// same one command throttling uses); the message is taken down on unmount.
function useSearchWorkerErrorMessage(dispatch: Dispatch) {
  useEffect(() => {
    return () => {
      dispatch(hideMessage({ id: WORKER_ERROR_MESSAGE_ID }));
    };
  }, [dispatch]);

  return useCallback(() => {
    dispatch(
      showMessage({
        id: WORKER_ERROR_MESSAGE_ID,
        name: WORKER_ERROR_MESSAGE_ID,
        message: translate('GameSearchAutosuggestUnavailable'),
        type: messageTypes.WARNING,
        hideAfter: 10,
      })
    );
  }, [dispatch]);
}

export default useSearchWorkerErrorMessage;
