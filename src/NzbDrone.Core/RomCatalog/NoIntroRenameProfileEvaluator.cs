using System;
using System.IO;
using NzbDrone.Core.Organizer;

namespace NzbDrone.Core.RomCatalog
{
    public static class NoIntroRenameProfileEvaluator
    {
        /// <summary>
        /// Whether files are meant to go by their catalog name. Under the other
        /// profiles Gamarr's own naming applies, so no name is wrong.
        /// </summary>
        public static bool UsesCatalogNames(RenameProfile renameProfile)
        {
            return renameProfile is RenameProfile.NoIntroCanonical or RenameProfile.NoIntroPreserveById;
        }

        public static string GetExpectedFileName(NoIntroCatalogEntry catalogEntry, string actualFileName, RenameProfile renameProfile)
        {
            var canonical = AsNameOf(catalogEntry.CanonicalFileName, actualFileName);
            var numbered = AsNameOf(catalogEntry.NumberedCanonicalFileName, actualFileName);

            if (renameProfile == RenameProfile.NoIntroPreserveById && !string.IsNullOrWhiteSpace(numbered))
            {
                return numbered;
            }

            if (renameProfile == RenameProfile.NoIntroPreserveById && IsByIdFileName(actualFileName, canonical))
            {
                return actualFileName;
            }

            return canonical;
        }

        public static bool MatchesProfile(NoIntroCatalogEntry catalogEntry, string actualFileName, RenameProfile renameProfile)
        {
            if (!UsesCatalogNames(renameProfile))
            {
                return true;
            }

            var canonical = AsNameOf(catalogEntry.CanonicalFileName, actualFileName);

            if (actualFileName.Equals(canonical, StringComparison.Ordinal))
            {
                return true;
            }

            if (renameProfile != RenameProfile.NoIntroPreserveById)
            {
                return false;
            }

            var numbered = AsNameOf(catalogEntry.NumberedCanonicalFileName, actualFileName);

            return !string.IsNullOrWhiteSpace(numbered)
                ? actualFileName.Equals(numbered, StringComparison.Ordinal)
                : IsByIdFileName(actualFileName, canonical);
        }

        // Catalogs name the ROM. A zip of it goes by the ROM's name with its own
        // extension.
        private static string AsNameOf(string catalogFileName, string actualFileName)
        {
            return !string.IsNullOrWhiteSpace(catalogFileName) && RomPayload.IsZip(actualFileName)
                ? Path.ChangeExtension(catalogFileName, Path.GetExtension(actualFileName))
                : catalogFileName;
        }

        private static bool IsByIdFileName(string actualFileName, string canonicalFileName)
        {
            if (string.IsNullOrWhiteSpace(actualFileName) || string.IsNullOrWhiteSpace(canonicalFileName))
            {
                return false;
            }

            var prefix = $" - {canonicalFileName}";
            return actualFileName.EndsWith(prefix, StringComparison.Ordinal);
        }
    }
}
