// index.html and index.ts fill window.Gamarr before any other module loads, and
// modules read it while they load. Tests get the same guarantee here.
window.Gamarr = {
  analytics: false,
  apiKey: 'test-api-key',
  apiRoot: '/api/v3',
  branch: 'main',
  instanceName: 'Gamarr',
  isProduction: true,
  release: '1.0.0.0-main',
  theme: 'auto',
  urlBase: '',
  userHash: '',
  version: '1.0.0.0',
};
