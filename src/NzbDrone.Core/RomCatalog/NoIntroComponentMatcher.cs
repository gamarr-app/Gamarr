using System;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games.Components;

namespace NzbDrone.Core.RomCatalog
{
    /// <summary>
    /// Which No-Intro catalog entries a component slot stands for. Renaming a
    /// file to its catalog name and listing a slot's catalog matches in the UI
    /// both ask this, so the answer lives here.
    /// </summary>
    public static class NoIntroComponentMatcher
    {
        public static bool IsNoIntroComponent(GameComponent component)
        {
            return component?.ComponentType is GameComponentType.NoIntroRetailRom or
                GameComponentType.NoIntroMultiboot or
                GameComponentType.NoIntroVideo or
                GameComponentType.NoIntroBios or
                GameComponentType.NoIntroRomhackOrUnverified;
        }

        /// <summary>
        /// A No-Intro slot is keyed by the slug of its entry's canonical name,
        /// so that is the exact match. Any component, a No-Intro one whose key
        /// does not match included, also matches an entry by title: the entry
        /// is the slot's title, a revision or region variant of it
        /// ("Title (...)"), or a clone of it.
        /// </summary>
        public static bool IsComponentMatch(GameComponent component, NoIntroCatalogEntry entry)
        {
            if (component == null || entry == null || entry.CanonicalName.IsNullOrWhiteSpace())
            {
                return false;
            }

            if (IsNoIntroComponent(component) &&
                component.Key?.EndsWith($":{NzbDrone.Core.Parser.Parser.ToUrlSlug(entry.CanonicalName, true)}", StringComparison.Ordinal) == true)
            {
                return true;
            }

            return IsTitleMatch(component.Title, entry);
        }

        public static bool IsTitleMatch(string componentTitle, NoIntroCatalogEntry entry)
        {
            if (entry == null || entry.CanonicalName.IsNullOrWhiteSpace())
            {
                return false;
            }

            if (!entry.ParentCanonicalName.IsNullOrWhiteSpace() && entry.ParentCanonicalName == componentTitle)
            {
                return true;
            }

            return entry.CanonicalName == componentTitle || entry.CanonicalName.StartsWith($"{componentTitle} (", StringComparison.Ordinal);
        }
    }
}
