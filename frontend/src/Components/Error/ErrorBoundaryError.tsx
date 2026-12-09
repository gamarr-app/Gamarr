import { useContext, useEffect, useMemo, useState } from 'react';
import { ReactReduxContext } from 'react-redux';
import StackTrace from 'stacktrace-js';
import Link from 'Components/Link/Link';
import {
  buildReportProblemUrl,
  ReportProblemStatus,
} from 'Utilities/Report/reportProblem';
import translate from 'Utilities/String/translate';
import styles from './ErrorBoundaryError.css';

export interface ErrorBoundaryErrorProps {
  className: string;
  messageClassName: string;
  detailsClassName: string;
  message: string;
  error: Error;
  info: {
    componentStack: string;
  };
}

function ErrorBoundaryError(props: ErrorBoundaryErrorProps) {
  const {
    className = styles.container,
    messageClassName = styles.message,
    detailsClassName = styles.details,
    message = translate('ErrorLoadingContent'),
    error,
    info,
  } = props;

  const [detailedError, setDetailedError] = useState<
    StackTrace.StackFrame[] | null
  >(null);

  useEffect(() => {
    if (error) {
      StackTrace.fromError(error).then((de) => {
        setDetailedError(de);
      });
    } else {
      setDetailedError(null);
    }
  }, [error, setDetailedError]);

  // The store may be missing or never have loaded the system status; the URL
  // builder then falls back to window.Gamarr.
  const reduxContext = useContext(ReactReduxContext);

  const reportProblemUrl = useMemo(() => {
    let status: ReportProblemStatus | undefined = undefined;

    try {
      status = reduxContext?.store.getState()?.system?.status?.item;
    } catch {
      // Keep going without the system status.
    }

    return buildReportProblemUrl(status, {
      message: error?.message,
      stack: error?.stack,
    });
  }, [reduxContext, error]);

  return (
    <div className={className}>
      <div className={messageClassName}>{message}</div>

      <div className={styles.imageContainer}>
        <img
          alt=""
          className={styles.image}
          src={`${window.Gamarr.urlBase}/Content/Images/error.png`}
        />
      </div>

      <div>
        <Link to={reportProblemUrl}>{translate('ReportAProblemOnGitHub')}</Link>
      </div>

      <details className={detailsClassName}>
        {error ? <div>{error.message}</div> : null}

        {detailedError ? (
          detailedError.map((d, index) => {
            return (
              <div key={index}>
                {`  at ${d.functionName} (${d.fileName}:${d.lineNumber}:${d.columnNumber})`}
              </div>
            );
          })
        ) : (
          <div>{info.componentStack}</div>
        )}

        <div className={styles.version}>Version: {window.Gamarr.version}</div>
      </details>
    </div>
  );
}

export default ErrorBoundaryError;
