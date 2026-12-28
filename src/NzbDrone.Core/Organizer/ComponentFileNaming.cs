using System;
using System.Collections.Generic;
using System.IO;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.Organizer
{
    // How an update or DLC file is named: which format, which tokens only it
    // has, and which folder of the game folder it lands in.
    internal static class ComponentFileNaming
    {
        // Null when the standard game format applies.
        public static string GetFormat(NamingConfig namingConfig, ComponentNameContext component)
        {
            var format = component?.Type switch
            {
                GameComponentType.Update => namingConfig.UpdateFileFormat,
                GameComponentType.Dlc => namingConfig.DlcFileFormat,
                _ => null
            };

            return format.IsNullOrWhiteSpace() ? null : format;
        }

        public static void AddTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, ComponentNameContext component, Func<string, string, string> truncate)
        {
            var dlcTitle = component?.Type == GameComponentType.Dlc ? component.DlcTitle : null;
            var updateVersion = component?.Type == GameComponentType.Update && component.UpdateVersion?.HasValue == true
                ? component.UpdateVersion.ToString()
                : null;

            tokenHandlers["{DLC Title}"] = m => truncate(dlcTitle, m.CustomFormat);
            tokenHandlers["{DLC CleanTitle}"] = m => truncate(FileNameBuilder.CleanTitle(dlcTitle ?? string.Empty), m.CustomFormat);
            tokenHandlers["{Update Version}"] = m => updateVersion ?? string.Empty;
        }

        // The Updates / DLC format names the file inside that unit's folder of
        // the game folder. The folder is not the user's to choose: the library
        // reads a file's unit (and so its component) back from the leading
        // folder, so a file named outside it would turn into a base game file
        // on the next scan. A format that already starts with the folder is
        // taken as written. Null when the format produced no name.
        public static string PathInUnitFolder(List<string> components, ComponentNameContext component)
        {
            var unitFolder = component.Type == GameComponentType.Update ? GameFileUnit.UpdatesFolder : GameFileUnit.DlcFolder;

            if (components.Count > 0 && string.Equals(components[0], unitFolder, StringComparison.OrdinalIgnoreCase))
            {
                components.RemoveAt(0);
            }

            if (components.Count == 0)
            {
                return null;
            }

            components.Insert(0, unitFolder);

            return Path.Combine(components.ToArray());
        }
    }
}
