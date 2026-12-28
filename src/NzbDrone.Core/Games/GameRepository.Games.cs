using System;
using System.Collections.Generic;
using System.Linq;
using Dapper;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.MediaFiles;

namespace NzbDrone.Core.Games
{
    internal static class GameQueryJoins
    {
        // Game.GameFile is the primary file (Games.GameFileId), as in Radarr.
        // Every query path joins it through here: joining GameFiles on GameId
        // instead yields one row per file and Map keeps an arbitrary one.
        public static SqlBuilder JoinPrimaryFile(this SqlBuilder builder) =>
            builder.LeftJoin<Game, GameFile>((m, f) => m.GameFileId == f.Id);
    }

    // The queries Radarr has no counterpart for: the Steam and RAWG ids, RAWG
    // recommendations and DLC.
    public partial class GameRepository
    {
        public List<Game> FindAllByExternalIds(int igdbId, int steamAppId, int rawgId)
        {
            var results = new List<Game>();

            if (igdbId > 0)
            {
                results.AddRange(Query(x => x.GameMetadata.Value.IgdbId == igdbId));
            }

            if (steamAppId > 0)
            {
                results.AddRange(Query(x => x.GameMetadata.Value.SteamAppId == steamAppId));
            }

            if (rawgId > 0)
            {
                results.AddRange(Query(x => x.GameMetadata.Value.RawgId == rawgId));
            }

            return results.DistinctBy(x => x.Id).ToList();
        }

        // Primary identifier - Steam App ID
        public Game FindBySteamAppId(int steamAppId)
        {
            return Query(x => x.GameMetadata.Value.SteamAppId == steamAppId).FirstOrDefault();
        }

        public List<int> AllGameSteamAppIds()
        {
            using (var conn = _database.OpenConnection())
            {
                return conn.Query<int>("SELECT \"SteamAppId\" FROM \"GameMetadata\" JOIN \"Games\" ON (\"Games\".\"GameMetadataId\" = \"GameMetadata\".\"Id\") WHERE \"SteamAppId\" > 0").ToList();
            }
        }

        public List<int> AllGameRawgIds()
        {
            using (var conn = _database.OpenConnection())
            {
                return conn.Query<int>("SELECT \"RawgId\" FROM \"GameMetadata\" JOIN \"Games\" ON (\"Games\".\"GameMetadataId\" = \"GameMetadata\".\"Id\") WHERE \"RawgId\" > 0").ToList();
            }
        }

        // Secondary identifier - RAWG ID
        public Game FindByRawgId(int rawgId)
        {
            // Every Steam and IGDB game stores RawgId 0, so 0 would match the
            // first of them
            if (rawgId <= 0)
            {
                return null;
            }

            return Query(x => x.GameMetadata.Value.RawgId == rawgId).FirstOrDefault();
        }

        public List<int> GetRawgRecommendations()
        {
            // Import list exclusions carry no RAWG id, so only the library's are known
            return GetRecommendations("RawgRecommendations", "SELECT \"RawgId\" FROM \"GameMetadata\" WHERE \"RawgId\" > 0");
        }

        // Ids the library's games recommend, leaving out knownIds: a few as they
        // come, then the most often named
        private List<int> GetRecommendations(string recommendationsColumn, string knownIds)
        {
            if (_database.DatabaseType == DatabaseType.SQLite && _database.Version < new Version("3.9.0"))
            {
                return new List<int>();
            }

            var isPostgres = _database.DatabaseType == DatabaseType.PostgreSQL;
            var recommendation = isPostgres ? "CAST(\"value\" AS INT)" : "CAST(\"j\".\"value\" AS INT)";
            var eachRecommendation = isPostgres
                ? $", json_array_elements_text((\"GameMetadata\".\"{recommendationsColumn}\")::json)"
                : $" CROSS JOIN json_each(\"GameMetadata\".\"{recommendationsColumn}\") AS \"j\"";

            var rows = $@"{recommendation} AS ""Rec"" FROM ""GameMetadata""
                          JOIN ""Games"" ON ""Games"".""GameMetadataId"" = ""GameMetadata"".""Id""{eachRecommendation}
                          WHERE {recommendation} NOT IN ({knownIds})";

            var sql = $@"SELECT DISTINCT ""Rec"" FROM (
                             SELECT ""Rec"" FROM (SELECT DISTINCT {rows} LIMIT 10) AS ""sample""
                             UNION
                             SELECT ""Rec"" FROM (SELECT {rows} GROUP BY {recommendation} ORDER BY count(*) DESC LIMIT 120) AS ""popular""
                         ) AS ""recommended""
                         LIMIT 100";

            using (var conn = _database.OpenConnection())
            {
                return conn.Query<int>(sql).ToList();
            }
        }

        public List<Game> GetDlcsForGame(int parentIgdbId)
        {
            return Query(x => x.GameMetadata.Value.ParentGameId == parentIgdbId);
        }

        public Game GetParentGame(int parentIgdbId)
        {
            return Query(x => x.GameMetadata.Value.IgdbId == parentIgdbId).FirstOrDefault();
        }

        public List<Game> GetAllDlcs()
        {
            return Query(x =>
                x.GameMetadata.Value.GameType == GameType.DlcAddon ||
                x.GameMetadata.Value.GameType == GameType.Expansion ||
                x.GameMetadata.Value.GameType == GameType.StandaloneExpansion ||
                x.GameMetadata.Value.GameType == GameType.Episode ||
                x.GameMetadata.Value.GameType == GameType.Season ||
                x.GameMetadata.Value.GameType == GameType.Pack);
        }

        public List<Game> GetMainGamesOnly()
        {
            return Query(x =>
                x.GameMetadata.Value.GameType == GameType.MainGame ||
                x.GameMetadata.Value.GameType == GameType.Remake ||
                x.GameMetadata.Value.GameType == GameType.Remaster ||
                x.GameMetadata.Value.GameType == GameType.ExpandedGame ||
                x.GameMetadata.Value.GameType == GameType.Port);
        }
    }
}
