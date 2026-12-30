const fs = require('fs');
const path = require('path');
const _ = require('lodash');

const PLUGIN_NAME = 'IndexHtmlPlugin';

/**
 * Renders index.ejs into index.html with the entrypoint's script and stylesheet
 * URLs. The template sees the same `htmlWebpackPlugin.files` object that
 * html-webpack-plugin passes, so index.ejs stays identical to Radarr's. That
 * plugin is not used because it depends on html-minifier-terser, which has open
 * security advisories and no fixed release.
 */
class IndexHtmlPlugin {
  constructor({ template, filename }) {
    this.template = template;
    this.filename = filename;
  }

  apply(compiler) {
    const { Compilation, WebpackError, sources } = compiler.webpack;
    const templatePath = path.resolve(compiler.context, this.template);

    compiler.hooks.thisCompilation.tap(PLUGIN_NAME, (compilation) => {
      // Re-render when the template changes in watch mode.
      compilation.fileDependencies.add(templatePath);

      // After content hashes are final, so the URLs match the emitted files.
      const stage = Compilation.PROCESS_ASSETS_STAGE_REPORT;

      compilation.hooks.processAssets.tap({ name: PLUGIN_NAME, stage }, () => {
        try {
          const render = _.template(fs.readFileSync(templatePath, 'utf8'));
          const html = render({
            htmlWebpackPlugin: { files: getEntryFiles(compilation) },
          });

          compilation.emitAsset(this.filename, new sources.RawSource(html));
        } catch (e) {
          const error = new WebpackError(`${PLUGIN_NAME}: ${e.message}`);
          compilation.errors.push(error);
        }
      });
    });
  }
}

function getEntryFiles(compilation) {
  const { publicPath } = compilation.outputOptions;
  const files = new Set();

  for (const entrypoint of compilation.entrypoints.values()) {
    for (const file of entrypoint.getFiles()) {
      if (!compilation.getAsset(file)?.info.hotModuleReplacement) {
        files.add(file);
      }
    }
  }

  const withExtension = (extension) =>
    [...files]
      .filter((file) => file.endsWith(extension))
      .map((file) => publicPath + file);

  return { css: withExtension('.css'), js: withExtension('.js') };
}

module.exports = IndexHtmlPlugin;
