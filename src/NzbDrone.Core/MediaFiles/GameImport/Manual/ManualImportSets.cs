using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    /// <summary>
    /// The multi-file sets of one manual import run. Loose files picked for one
    /// game are the parts of one release (a .exe and its .bin files), not
    /// alternatives for each other: the first replaces the existing base like
    /// any base import, and the rest join it under their own names.
    /// </summary>
    internal sealed class ManualImportSets
    {
        private readonly Dictionary<int, int> _looseFileCounts;
        private readonly HashSet<int> _gamesWithImportedLead = new ();

        public ManualImportSets(IEnumerable<ManualImportFile> files, Func<string, bool> fileExists)
        {
            _looseFileCounts = files
                .Where(f => fileExists(f.Path))
                .Select(f => (f.GameId, f.Path))
                .Distinct()
                .GroupBy(f => f.GameId)
                .ToDictionary(g => g.Key, g => g.Count());
        }

        // Which part a loose file plays when several are imported for one game in
        // one run. Only a plain base import takes part: folders import whole,
        // files already inside the game folder are not moved, components land in
        // their own subfolder and an archive entry is named from the archive.
        public ImportSetRole GetSetRole(LocalGame localGame, ManualImportFile file, bool existingFile)
        {
            if (existingFile || localGame.IsComponentRelease || localGame.ArchiveInspection != null)
            {
                return ImportSetRole.None;
            }

            if (!_looseFileCounts.TryGetValue(file.GameId, out var count) || count < 2)
            {
                return ImportSetRole.None;
            }

            return _gamesWithImportedLead.Contains(file.GameId) ? ImportSetRole.Member : ImportSetRole.Lead;
        }

        // The set only has a lead once one actually landed; if it failed, the
        // next file takes the lead instead of joining nothing.
        public void Record(LocalGame localGame, int gameId, List<ImportResult> results)
        {
            if (localGame.SetRole == ImportSetRole.Lead && results.Any(r => r.Result == ImportResultType.Imported))
            {
                _gamesWithImportedLead.Add(gameId);
            }
        }
    }
}
