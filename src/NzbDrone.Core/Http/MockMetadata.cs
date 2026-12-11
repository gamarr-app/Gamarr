using System;
using System.IO;

namespace NzbDrone.Core.Http
{
    /// <summary>
    /// Whether the metadata sources are mocked, and where the mock data lives.
    /// The HTTP interceptor, the mock dispatcher and the IGDB proxies and auth
    /// service all switch on the same GAMARR_MOCK_METADATA variable and read the
    /// same MockData folder, so they ask here.
    /// </summary>
    public static class MockMetadata
    {
        public static bool IsEnabled()
        {
            // Check both uppercase and lowercase variants due to case-sensitive
            // environment variables on Linux and StringDictionary lowercasing keys
            var envValue = Environment.GetEnvironmentVariable("GAMARR_MOCK_METADATA")
                        ?? Environment.GetEnvironmentVariable("gamarr_mock_metadata");

            return !string.IsNullOrEmpty(envValue) &&
                   (envValue.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                    envValue.Equals("1", StringComparison.OrdinalIgnoreCase));
        }

        public static string FindDataPath()
        {
            // Check environment variable first (both cases for Linux compatibility)
            var envPath = Environment.GetEnvironmentVariable("GAMARR_MOCK_DATA_PATH")
                       ?? Environment.GetEnvironmentVariable("gamarr_mock_data_path");

            if (!string.IsNullOrEmpty(envPath) && Directory.Exists(envPath))
            {
                return envPath;
            }

            // Try common locations relative to the app directory
            var appDir = AppDomain.CurrentDomain.BaseDirectory;
            var possiblePaths = new[]
            {
                Path.Combine(appDir, "MockData"),
                Path.Combine(appDir, "Files", "MockData"),
                Path.Combine(appDir, "..", $"net{Environment.Version.Major}.{Environment.Version.Minor}", "Files", "MockData"),
                Path.Combine(appDir, "..", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(appDir, "..", "..", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(appDir, "..", "..", "..", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(appDir, "..", "..", "..", "..", "NzbDrone.Core.Test", "Files", "MockData"),
                Path.Combine(appDir, "..", "..", "..", "..", "src", "NzbDrone.Core.Test", "Files", "MockData")
            };

            foreach (var path in possiblePaths)
            {
                var fullPath = Path.GetFullPath(path);

                if (Directory.Exists(fullPath))
                {
                    return fullPath;
                }
            }

            // Try to find it from the source root if running in development
            var sourceRoot = FindSourceRoot(appDir);

            if (!string.IsNullOrEmpty(sourceRoot))
            {
                var srcPath = Path.Combine(sourceRoot, "src", "NzbDrone.Core.Test", "Files", "MockData");

                if (Directory.Exists(srcPath))
                {
                    return srcPath;
                }
            }

            return null;
        }

        private static string FindSourceRoot(string startPath)
        {
            var current = startPath;

            while (!string.IsNullOrEmpty(current))
            {
                // Check for .git directory or solution file as indicators of source root
                if (Directory.Exists(Path.Combine(current, ".git")) ||
                    File.Exists(Path.Combine(current, "Gamarr.sln")))
                {
                    return current;
                }

                var parent = Directory.GetParent(current);

                if (parent == null)
                {
                    break;
                }

                current = parent.FullName;
            }

            return null;
        }
    }
}
