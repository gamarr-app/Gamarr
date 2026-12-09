import SystemStatus from 'typings/SystemStatus';

const NewIssueUrl = 'https://github.com/gamarr-app/Gamarr/issues/new';
const Template = 'bug_report.yml';

// GitHub accepts long prefill URLs but browsers, proxies and GitHub itself
// start refusing them somewhere past this.
export const MaxUrlLength = 6000;

const MaxMessageLength = 300;
const MaxStackLines = 8;
const MaxStackLineLength = 160;
const MaxUserAgentLength = 300;

export interface ReportProblemError {
  message?: string;
  stack?: string;
}

// Only fields that describe the install, never where it lives or how to reach
// it. Issues are public.
export type ReportProblemStatus = Partial<
  Pick<
    SystemStatus,
    | 'version'
    | 'branch'
    | 'osName'
    | 'osVersion'
    | 'isContainerized'
    | 'databaseType'
    | 'databaseVersion'
  >
>;

const UrlPattern = /[a-z][a-z0-9+.-]*:\/\/[^\s)'"]*/gi;
const Ipv4Pattern = /\b\d{1,3}(?:\.\d{1,3}){3}\b/g;
const WindowsPathPattern = /\b[a-z]:\\[^\s)'"]*/gi;
const PosixPathPattern = /(^|[\s(=:'"])\/[^\s/)'"]+(?:\/[^\s)'"]*)+/g;

// Removes anything that could identify the install or the machine: URLs,
// addresses and file system paths.
export function stripSensitive(text: string): string {
  return text
    .replace(UrlPattern, '<url>')
    .replace(WindowsPathPattern, '<path>')
    .replace(PosixPathPattern, '$1<path>')
    .replace(Ipv4Pattern, '<host>');
}

function truncate(text: string, length: number): string {
  return text.length > length ? `${text.slice(0, length)}...` : text;
}

function getBrowserUserAgent(): string | undefined {
  return typeof navigator === 'undefined' ? undefined : navigator.userAgent;
}

export function buildSystemInfo(
  status: ReportProblemStatus | undefined,
  userAgent: string | undefined = getBrowserUserAgent()
): string {
  const gamarr = typeof window === 'undefined' ? undefined : window.Gamarr;
  const version = status?.version || gamarr?.version;
  const branch = status?.branch || gamarr?.branch;
  const lines: string[] = [];

  if (version) {
    lines.push(`- Gamarr: ${version}`);
  }

  if (branch) {
    lines.push(`- Branch: ${branch}`);
  }

  const os = [status?.osName, status?.osVersion].filter(Boolean).join(' ');

  if (os) {
    lines.push(`- OS: ${os}`);
  }

  if (typeof status?.isContainerized === 'boolean') {
    lines.push(`- Docker: ${status.isContainerized ? 'Yes' : 'No'}`);
  }

  const database = [status?.databaseType, status?.databaseVersion]
    .filter(Boolean)
    .join(' ');

  if (database) {
    lines.push(`- Database: ${database}`);
  }

  if (userAgent) {
    lines.push(`- Browser: ${truncate(userAgent, MaxUserAgentLength)}`);
  }

  return lines.join('\n');
}

function buildErrorParts(error: ReportProblemError | undefined) {
  const message = truncate(
    stripSensitive(String(error?.message ?? '')).trim(),
    MaxMessageLength
  );

  const stack = String(error?.stack ?? '')
    .split('\n')
    .map((line) => truncate(stripSensitive(line).trim(), MaxStackLineLength))
    .filter((line) => line && line !== message)
    .slice(0, MaxStackLines)
    .join('\n');

  return { message, stack };
}

function toUrl(fields: Record<string, string>): string {
  const params = new URLSearchParams({ template: Template });

  Object.entries(fields).forEach(([key, value]) => {
    if (value) {
      params.set(key, value);
    }
  });

  return `${NewIssueUrl}?${params.toString()}`;
}

// Builds the link that opens GitHub's bug report form with the system field
// (and, for a crash, the error) already filled in. Never throws: on any
// failure it falls back to the bare form.
export function buildReportProblemUrl(
  status?: ReportProblemStatus,
  error?: ReportProblemError,
  userAgent?: string
): string {
  try {
    const system = buildSystemInfo(status, userAgent);
    const { message, stack } = buildErrorParts(error);
    const whatHappened = message
      ? `Gamarr showed an error screen: ${message}`
      : '';

    const candidates: Record<string, string>[] = [
      { system, 'what-happened': whatHappened, logs: stack },
      { system, 'what-happened': whatHappened },
      { system },
    ];

    for (const fields of candidates) {
      const url = toUrl(fields);

      if (url.length <= MaxUrlLength) {
        return url;
      }
    }

    return toUrl({});
  } catch {
    return toUrl({});
  }
}
