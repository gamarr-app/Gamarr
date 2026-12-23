module.exports = {
  testEnvironment: "jsdom",
  setupFiles: ["<rootDir>/frontend/jest.setup.js"],
  roots: ["<rootDir>/frontend/src"],
  moduleDirectories: ["node_modules", "frontend/src", "frontend/src/Shims"],
  moduleFileExtensions: ["ts", "tsx", "js", "jsx"],
  moduleNameMapper: {
    "\\.css$": "identity-obj-proxy",
  },
  transform: {
    "^.+\\.(js|jsx|ts|tsx)$": [
      "babel-jest",
      { configFile: "./frontend/babel.config.js" },
    ],
  },
  // redux-actions ships only ES modules, which jest can't require untransformed
  transformIgnorePatterns: ["/node_modules/(?!redux-actions/)"],
};
