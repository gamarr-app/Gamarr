using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using NLog;

namespace NzbDrone.Core.MetadataSource.IGDB
{
    /// <summary>
    /// Answers IGDB queries from files on disk, for mock metadata mode.
    /// </summary>
    internal class IgdbMockData
    {
        private readonly string _mockDataPath;
        private readonly Logger _logger;

        public IgdbMockData(string mockDataPath, Logger logger)
        {
            _mockDataPath = mockDataPath;
            _logger = logger;
        }

        public List<T> Load<T>(string query)
            where T : class
        {
            if (string.IsNullOrEmpty(_mockDataPath))
            {
                _logger.Warn("Mock mode enabled but no mock data path found");
                return new List<T>();
            }

            // Parse query for ID lookup: "where id = X" or "where id = (X, Y, Z)"
            var idMatch = Regex.Match(query, @"where\s+id\s*=\s*(\d+)", RegexOptions.IgnoreCase);
            if (idMatch.Success)
            {
                var igdbId = idMatch.Groups[1].Value;
                var content = LoadMockFile($"igdb_game_{igdbId}.json");
                if (content != null)
                {
                    _logger.Debug("Mock: Loaded game data for IGDB ID {0}", igdbId);
                    return JsonConvert.DeserializeObject<List<T>>(content) ?? new List<T>();
                }

                _logger.Debug("Mock: No data file for IGDB ID {0}", igdbId);
                return new List<T>();
            }

            // Parse query for multi-ID lookup: "where id = (X, Y, Z)"
            var multiIdMatch = Regex.Match(query, @"where\s+id\s*=\s*\(([^)]+)\)", RegexOptions.IgnoreCase);
            if (multiIdMatch.Success)
            {
                var results = new List<T>();
                var ids = multiIdMatch.Groups[1].Value.Split(',');
                foreach (var id in ids)
                {
                    var trimmedId = id.Trim();
                    var content = LoadMockFile($"igdb_game_{trimmedId}.json");
                    if (content != null)
                    {
                        var items = JsonConvert.DeserializeObject<List<T>>(content);
                        if (items != null)
                        {
                            results.AddRange(items);
                        }
                    }
                }

                return results;
            }

            // Parse query for search: search "term"
            var searchMatch = Regex.Match(query, @"search\s+""([^""]+)""", RegexOptions.IgnoreCase);
            if (searchMatch.Success)
            {
                var rawTerm = searchMatch.Groups[1].Value;
                var searchTerm = rawTerm.ToLowerInvariant().Replace(" ", "").Replace("-", "");

                _logger.Debug("Mock: Search for '{0}' (normalized: '{1}')", rawTerm, searchTerm);

                // Try exact match first
                var content = LoadMockFile($"igdb_search_{searchTerm}.json");
                if (content != null)
                {
                    return JsonConvert.DeserializeObject<List<T>>(content) ?? new List<T>();
                }

                // Try partial matches
                var files = Directory.GetFiles(_mockDataPath, "igdb_search_*.json");
                foreach (var file in files)
                {
                    var fileName = Path.GetFileNameWithoutExtension(file);
                    var fileTerm = fileName.Replace("igdb_search_", "").ToLowerInvariant();
                    if (searchTerm.Contains(fileTerm) || fileTerm.Contains(searchTerm))
                    {
                        content = File.ReadAllText(file);
                        return JsonConvert.DeserializeObject<List<T>>(content) ?? new List<T>();
                    }
                }

                _logger.Debug("Mock: No search results for '{0}'", rawTerm);
                return new List<T>();
            }

            // Parse query for external_games (Steam ID lookup)
            var uidMatch = Regex.Match(query, @"uid\s*=\s*""(\d+)""", RegexOptions.IgnoreCase);
            if (uidMatch.Success)
            {
                var steamId = uidMatch.Groups[1].Value;
                var content = LoadMockFile($"igdb_external_{steamId}.json");
                if (content != null)
                {
                    return JsonConvert.DeserializeObject<List<T>>(content) ?? new List<T>();
                }

                return new List<T>();
            }

            _logger.Debug("Mock: Could not parse query, returning empty: {0}",
                query.Length > 100 ? query.Substring(0, 100) : query);
            return new List<T>();
        }

        private string LoadMockFile(string fileName)
        {
            if (string.IsNullOrEmpty(_mockDataPath))
            {
                return null;
            }

            var filePath = Path.Combine(_mockDataPath, fileName);
            if (File.Exists(filePath))
            {
                return File.ReadAllText(filePath);
            }

            return null;
        }
    }
}
