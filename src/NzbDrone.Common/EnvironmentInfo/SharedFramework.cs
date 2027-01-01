using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NzbDrone.Common.EnvironmentInfo
{
    public interface ISharedFramework
    {
        bool IsRemoved();
    }

    // A framework-dependent install runs on the .NET folders the OS installed. A
    // package manager upgrading .NET deletes them under the running process, and
    // from then on any framework assembly not loaded yet fails to load until a
    // restart. Everything here is in System.Private.CoreLib or already loaded, so
    // it still works in that state.
    public class SharedFramework : ISharedFramework
    {
        private static readonly List<string> RunningFolders = GetFolders(
            typeof(object).Assembly.Location,
            AppContext.GetData("APP_CONTEXT_DEPS_FILES") as string,
            AppContext.BaseDirectory);

        // The runtime's own folder, plus the folder of every other framework the
        // host loaded (ASP.NET Core has its own), each known by its deps.json.
        // Anything in the app folder is bundled with us, not shared.
        public static List<string> GetFolders(string runtimeAssemblyLocation, string depsFiles, string appFolder)
        {
            // Single-file bundle: there is no runtime folder to watch.
            if (string.IsNullOrEmpty(runtimeAssemblyLocation))
            {
                return new List<string>();
            }

            var bundled = Path.TrimEndingDirectorySeparator(appFolder);

            return (depsFiles ?? string.Empty)
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Prepend(runtimeAssemblyLocation)
                .Select(file => Path.GetDirectoryName(file))
                .Where(folder => !string.IsNullOrEmpty(folder) && !string.Equals(folder, bundled, StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .ToList();
        }

        public static bool IsAnyMissing(IEnumerable<string> folders, Func<string, bool> folderExists)
        {
            return folders.Any(folder => !folderExists(folder));
        }

        public bool IsRemoved()
        {
            return IsAnyMissing(RunningFolders, Directory.Exists);
        }
    }
}
