import {
  buildReportProblemUrl,
  MaxUrlLength,
  stripSensitive,
} from './reportProblem';

const status = {
  version: '1.2.3.4',
  branch: 'nightly',
  osName: 'ubuntu',
  osVersion: '24.04',
  isContainerized: true,
  databaseType: 'sqLite',
  databaseVersion: '3.46.0',
};

function paramsOf(url: string) {
  return new URL(url).searchParams;
}

describe('buildReportProblemUrl', () => {
  it('opens the bug report template with the system field', () => {
    const url = buildReportProblemUrl(status, undefined, 'TestBrowser/1.0');
    const params = paramsOf(url);

    expect(url).toContain('https://github.com/gamarr-app/Gamarr/issues/new?');
    expect(params.get('template')).toBe('bug_report.yml');

    const system = params.get('system');

    expect(system).toContain('Gamarr: 1.2.3.4');
    expect(system).toContain('Branch: nightly');
    expect(system).toContain('OS: ubuntu 24.04');
    expect(system).toContain('Docker: Yes');
    expect(system).toContain('Database: sqLite 3.46.0');
    expect(system).toContain('Browser: TestBrowser/1.0');
    expect(params.has('what-happened')).toBe(false);
  });

  it('falls back to window.Gamarr when the status never loaded', () => {
    window.Gamarr = {
      version: '9.9.9',
      branch: 'develop',
    } as typeof window.Gamarr;

    const url = buildReportProblemUrl(undefined, undefined, '');

    expect(paramsOf(url).get('system')).toBe(
      '- Gamarr: 9.9.9\n- Branch: develop'
    );
  });

  it('ignores fields that identify the install', () => {
    const url = buildReportProblemUrl(
      {
        ...status,
        appData: '/home/secret/appdata',
        instanceName: 'MyHost',
      } as typeof status,
      undefined,
      'UA'
    );

    expect(url).not.toContain('secret');
    expect(url).not.toContain('MyHost');
  });

  it('prefills the error with URLs and paths stripped', () => {
    const url = buildReportProblemUrl(
      status,
      {
        message:
          'Failed to fetch http://192.168.1.5:6767/api/v3/game?apikey=abc',
        stack:
          'Error: boom\n    at fn (https://my.host.example:6767/static/main.js:1:2)\n    at other (/home/me/app/x.js:3:4)',
      },
      'UA'
    );
    const params = paramsOf(url);

    expect(params.get('what-happened')).toContain('Failed to fetch <url>');
    expect(params.get('logs')).toContain('at fn (<url>)');
    expect(params.get('logs')).toContain('at other (<path>)');
    expect(url).not.toContain('192.168');
    expect(url).not.toContain('apikey');
    expect(url).not.toContain('my.host');
    expect(url).not.toContain('home');
  });

  it('caps the url length', () => {
    const url = buildReportProblemUrl(
      status,
      {
        message: 'x'.repeat(50000),
        stack: Array.from({ length: 500 }, (_, i) => `at f${i}`).join('\n'),
      },
      'UA'.repeat(5000)
    );

    expect(url.length).toBeLessThanOrEqual(MaxUrlLength);
  });

  it('does not throw on odd errors', () => {
    expect(() =>
      buildReportProblemUrl(status, { message: null, stack: 5 } as never)
    ).not.toThrow();
  });
});

describe('stripSensitive', () => {
  it('strips urls, ips and paths', () => {
    expect(stripSensitive('a https://x.y/z b 10.0.0.1')).toBe(
      'a <url> b <host>'
    );
    expect(stripSensitive('read C:\\Games\\a.exe and /data/games/a')).toBe(
      'read <path> and <path>'
    );
  });
});
