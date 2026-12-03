const loose = true;

// Jest runs everything as CommonJS, where `import.meta` is a syntax error, and
// transform-modules-commonjs leaves it alone. An empty object reads the same as
// the bundled build, where no custom `import.meta` properties are set.
function importMetaToEmptyObject({ types: t }) {
  return {
    visitor: {
      MetaProperty(path) {
        if (path.node.meta.name === 'import') {
          path.replaceWith(t.objectExpression([]));
        }
      },
    },
  };
}

module.exports = {
  plugins: [
    '@babel/plugin-transform-logical-assignment-operators',

    // Stage 1
    '@babel/plugin-proposal-export-default-from',
    ['@babel/plugin-transform-optional-chaining', { loose }],
    ['@babel/plugin-transform-nullish-coalescing-operator', { loose }],

    // Stage 2
    '@babel/plugin-transform-export-namespace-from',

    // Stage 3
    ['@babel/plugin-transform-class-properties', { loose }],
    '@babel/plugin-syntax-dynamic-import',
  ],
  env: {
    development: {
      presets: [
        ['@babel/preset-react', { development: true, runtime: 'automatic' }],
        '@babel/preset-typescript',
      ],
      plugins: [
        'babel-plugin-inline-classnames',
      ],
    },
    production: {
      presets: [
        ['@babel/preset-react', { runtime: 'automatic' }],
        '@babel/preset-typescript',
      ],
      plugins: [],
    },
    test: {
      presets: [
        ['@babel/preset-react', { runtime: 'automatic' }],
        '@babel/preset-typescript',
      ],
      plugins: [
        '@babel/plugin-transform-modules-commonjs',
        importMetaToEmptyObject,
      ],
    },
  },
};
