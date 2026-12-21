
const path = require('path');
const webpack = require('webpack');
const { BundleAnalyzerPlugin } = require('webpack-bundle-analyzer');
const FileManagerPlugin = require('filemanager-webpack-plugin');
const HtmlWebpackPlugin = require('html-webpack-plugin');
const LiveReloadPlugin = require('webpack-livereload-plugin');
const MiniCssExtractPlugin = require('mini-css-extract-plugin');
const TerserPlugin = require('terser-webpack-plugin');
const ForkTsCheckerWebpackPlugin = require('fork-ts-checker-webpack-plugin');

module.exports = (env) => {
  const uiFolder = 'UI';
  const frontendFolder = path.join(__dirname, '..');
  const srcFolder = path.join(frontendFolder, 'src');
  const isProduction = !!env.production;
  const isProfiling = isProduction && !!env.profile;
  const isAnalyze = !!env.analyze;

  const distFolder = path.resolve(frontendFolder, '..', '_output', uiFolder);

  // A chunk belongs to a worker entrypoint when any of its chunk groups carries
  // `worker: true` in its entry options. webpack's WorkerAndWorkletPlugin sets
  // that flag on every `new Worker(...)` entrypoint it creates
  // (node_modules/webpack/lib/dependencies/worker/WorkerAndWorkletPlugin.js), so
  // this identifies the worker chunk by how it was created rather than by name
  // or a hardcoded content hash.
  const isWorkerChunk = (chunk) => {
    for (const group of chunk.groupsIterable) {
      if (group.options && group.options.worker) {
        return true;
      }
    }

    return false;
  };

  console.log('Source Folder:', srcFolder);
  console.log('Output Folder:', distFolder);
  console.log('isProduction:', isProduction);
  console.log('isProfiling:', isProfiling);

  const config = {
    mode: isProduction ? 'production' : 'development',
    devtool: isProduction ? 'source-map' : 'eval-source-map',
    target: 'web',

    stats: {
      children: false,
    },

    cache: {
      type: 'filesystem',
      buildDependencies: {
        config: [__filename],
      },
    },

    watchOptions: {
      ignored: /node_modules/,
    },

    entry: {
      index: 'index.ts',
    },

    resolve: {
      extensions: [
        '.ts',
        '.tsx',
        '.js',
      ],
      modules: [
        srcFolder,
        path.join(srcFolder, 'Shims'),
        'node_modules',
      ],
      alias: {},
      fallback: {
        buffer: false,
        http: false,
        https: false,
        url: false,
        util: false,
        net: false,
      },
    },

    output: {
      path: distFolder,
      publicPath: '/',
      filename: isProduction ? '[name]-[contenthash].js' : '[name].js',
      sourceMapFilename: '[file].map',
    },

    optimization: {
      // Name the minifier instead of taking webpack's default. webpack 5.114
      // swapped terser for a JavaScript minifier of its own, which breaks
      // react-dom: every render commits nothing, so the UI is a blank page with
      // no error (#310). Setting it also keeps webpack's HTML minimizer off
      // index.html, whose attribute quotes the backend needs to add the URL base.
      minimizer: [
        new TerserPlugin({
          terserOptions: {
            compress: { passes: 2 },
          },
        }),
      ],
      moduleIds: 'deterministic',
      chunkIds: isProduction ? 'deterministic' : 'named',
      splitChunks: {
        // A worker chunk (created from `new Worker(new URL('./x.worker.ts', ...))`,
        // e.g. GameSearchInput's fuse.worker.ts) has no window/document global and
        // runs with its own webpack runtime. If splitChunks pulls shared deps like
        // fuse.js out into the regular `vendor` chunk, the worker's runtime has to
        // fetch that chunk at startup via `importScripts(publicPath + 'vendor-....js')`
        // (webpack/runtime/importScripts chunk loading). That root-relative URL can
        // fail to resolve against the worker's own base URL in some browser/extension
        // environments (opaque worker base), throwing
        // `Uncaught SyntaxError: Failed to execute 'importScripts' ... is invalid`
        // with no way for app code to recover (see Sentry JAVASCRIPT-8). Excluding
        // worker chunks from splitChunks means the worker bundle is self-contained —
        // no importScripts call is emitted for it at all. Duplicating fuse.js into
        // the worker chunk is the accepted cost.
        chunks: (chunk) => !isWorkerChunk(chunk),
        cacheGroups: {
          vendor: {
            test: /[\\/]node_modules[\\/]/,
            name: 'vendor',
            chunks: (chunk) => !isWorkerChunk(chunk),
            priority: 10,
          },
        },
      },
    },

    performance: {
      hints: isProduction ? 'warning' : false,
      maxAssetSize: 1024 * 1024,
      maxEntrypointSize: 1024 * 1024,
    },

    experiments: {
      topLevelAwait: true,
    },

    plugins: [
      new webpack.DefinePlugin({
        __DEV__: !isProduction,
        'process.env.NODE_ENV': isProduction ? JSON.stringify('production') : JSON.stringify('development'),
      }),

      // Drop moment's full locale set; only English is shipped.
      // moment defaults to lazy-requiring every locale, which webpack picks up
      // and emits as a 13 MB chunk.
      new webpack.IgnorePlugin({
        resourceRegExp: /^\.\/locale$/,
        contextRegExp: /moment$/,
      }),

      new MiniCssExtractPlugin({
        filename: 'Content/styles.css',
        chunkFilename: isProduction ? 'Content/[id]-[chunkhash].css' : 'Content/[id].css',
      }),

      new HtmlWebpackPlugin({
        template: 'frontend/src/index.ejs',
        filename: 'index.html',
        publicPath: '/',
        inject: false,
      }),

      new FileManagerPlugin({
        events: {
          onEnd: {
            copy: [
              // HTML
              {
                source: 'frontend/src/*.html',
                destination: distFolder,
              },

              // Fonts
              {
                source: 'frontend/src/Content/Fonts/*.*',
                destination: path.join(distFolder, 'Content/Fonts'),
              },

              // Icon Images
              {
                source: 'frontend/src/Content/Images/Icons/*.*',
                destination: path.join(distFolder, 'Content/Images/Icons'),
              },

              // Images
              {
                source: 'frontend/src/Content/Images/*.*',
                destination: path.join(distFolder, 'Content/Images'),
              },

              // Robots
              {
                source: 'frontend/src/Content/robots.txt',
                destination: path.join(distFolder, 'Content/robots.txt'),
              },

              // manifest.json and browserconfig.xml
              {
                source: 'frontend/src/Content/*.(json|xml)',
                destination: path.join(distFolder, 'Content'),
              },
            ],
          },
        },
      }),

      new ForkTsCheckerWebpackPlugin(),

      new LiveReloadPlugin(),
    ],

    resolveLoader: {
      modules: [
        'node_modules',
        'frontend/build/webpack/',
      ],
    },

    module: {
      rules: [
        {
          test: [/\.jsx?$/, /\.tsx?$/],
          exclude: /(node_modules|JsLibraries)/,
          use: [
            {
              loader: 'babel-loader',
              options: {
                configFile: `${frontendFolder}/babel.config.js`,
                envName: isProduction ? 'production' : 'development',
                presets: [
                  [
                    '@babel/preset-env',
                    {
                      modules: false,
                      loose: true,
                      debug: false,
                      useBuiltIns: 'entry',
                      corejs: '3.51',
                    },
                  ],
                ],
              },
            },
          ],
        },

        // CSS Modules
        {
          test: /\.css$/,
          exclude: /(node_modules|globals.css)/,
          use: [
            { loader: MiniCssExtractPlugin.loader },
            { loader: 'css-modules-typescript-loader' },
            {
              loader: 'css-loader',
              options: {
                importLoaders: 1,
                modules: {
                  localIdentName: isProduction ? '[name]/[local]/[hash:base64:5]' : '[name]/[local]',
                  namedExport: false,
                  exportLocalsConvention: 'asIs',
                },
              },
            },
            {
              loader: 'postcss-loader',
              options: {
                postcssOptions: {
                  config: 'frontend/postcss.config.js',
                },
              },
            },
          ],
        },

        // Global styles
        {
          test: /\.css$/,
          include: /(node_modules|globals.css)/,
          use: [
            'style-loader',
            {
              loader: 'css-loader',
            },
          ],
        },

        // Fonts
        {
          test: /\.woff(2)?(\?v=[0-9]\.[0-9]\.[0-9])?$/,
          use: [
            {
              loader: 'url-loader',
              options: {
                limit: 10240,
                mimetype: 'application/font-woff',
                emitFile: false,
                name: 'Content/Fonts/[name].[ext]',
              },
            },
          ],
        },

        {
          test: /\.(ttf|eot|eot?#iefix|svg)(\?v=[0-9]\.[0-9]\.[0-9])?$/,
          use: [
            {
              loader: 'file-loader',
              options: {
                emitFile: false,
                name: 'Content/Fonts/[name].[ext]',
              },
            },
          ],
        },
      ],
    },
  };

  if (isAnalyze) {
    config.plugins.push(new BundleAnalyzerPlugin());
  }

  if (isProfiling) {
    config.resolve.alias['react-dom$'] = 'react-dom/profiling';
    config.resolve.alias['scheduler/tracing'] = 'scheduler/tracing-profiling';

    config.optimization = {
      minimize: true,
      minimizer: [
        new TerserPlugin({
          terserOptions: {
            sourceMap: true, // Must be set to true if using source-maps in production
            mangle: false,
            keep_classnames: true,
            keep_fnames: true,
          },
        }),
      ],
    };
  }

  return config;
};
