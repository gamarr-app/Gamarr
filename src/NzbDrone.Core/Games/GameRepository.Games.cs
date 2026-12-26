using System;
using System.Collections.Generic;
using System.Linq;
using Dapper;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Games
{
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
            var recommendations = new List<int>();

            if (_database.DatabaseType == DatabaseType.SQLite && _database.Version < new Version("3.9.0"))
            {
                return recommendations;
            }

            using (var conn = _database.OpenConnection())
            {
                if (_database.DatabaseType == DatabaseType.PostgreSQL)
                {
                    recommendations = conn.Query<int>(@"SELECT DISTINCT ""Rec"" FROM (
                                                    SELECT DISTINCT ""Rec"" FROM
                                                    (
                                                    SELECT DISTINCT CAST(""value"" AS INT) AS ""Rec"" FROM ""GameMetadata"" JOIN ""Games"" ON ""Games"".""GameMetadataId"" = ""GameMetadata"".""Id"", json_array_elements_text((""GameMetadata"".""RawgRecommendations"")::json)
                                                    WHERE CAST(""value"" AS INT) NOT IN (SELECT ""RawgId"" FROM ""GameMetadata"" WHERE ""RawgId"" > 0 union SELECT ""RawgId"" from ""ImportExclusions"" WHERE ""RawgId"" > 0 as sub1) LIMIT 10
                                                    ) as sub2
                                                    UNION
                                                    SELECT ""Rec"" FROM
                                                    (
                                                    SELECT CAST(""value"" AS INT) AS ""Rec"" FROM ""GameMetadata"" JOIN ""Games"" ON ""Games"".""GameMetadataId"" = ""GameMetadata"".""Id"", json_array_elements_text((""GameMetadata"".""RawgRecommendations"")::json)
                                                    WHERE CAST(""value"" AS INT) NOT IN (SELECT ""RawgId"" FROM ""GameMetadata"" WHERE ""RawgId"" > 0 union SELECT ""RawgId"" from ""ImportExclusions"" WHERE ""RawgId"" > 0 as sub2)
                                                    GROUP BY ""Rec"" ORDER BY count(*) DESC LIMIT 120
                                                    ) as sub4
                                                    ) as sub5
                                                    LIMIT 100;").ToList();
                }
                else
                {
                    recommendations = conn.Query<int>(@"SELECT DISTINCT ""Rec"" FROM (
                                                    SELECT DISTINCT ""Rec"" FROM
                                                    (
                                                    SELECT DISTINCT CAST(""j"".""value"" AS INT) AS ""Rec"" FROM ""GameMetadata"" JOIN ""Games"" ON ""Games"".""GameMetadataId"" == ""GameMetadata"".""Id""
                                                    CROSS JOIN json_each(""GameMetadata"".""RawgRecommendations"") AS ""j""
                                                    WHERE ""Rec"" NOT IN (SELECT ""RawgId"" FROM ""GameMetadata"" WHERE ""RawgId"" > 0 union SELECT ""RawgId"" from ""ImportExclusions"" WHERE ""RawgId"" > 0) LIMIT 10
                                                    )
                                                    UNION
                                                    SELECT ""Rec"" FROM
                                                    (
                                                    SELECT CAST(""j"".""value"" AS INT) AS ""Rec"" FROM ""GameMetadata"" JOIN ""Games"" ON ""Games"".""GameMetadataId"" == ""GameMetadata"".""Id""
                                                    CROSS JOIN json_each(""GameMetadata"".""RawgRecommendations"") AS ""j""
                                                    WHERE ""Rec"" NOT IN (SELECT ""RawgId"" FROM ""GameMetadata"" WHERE ""RawgId"" > 0 union SELECT ""RawgId"" from ""ImportExclusions"" WHERE ""RawgId"" > 0)
                                                    GROUP BY ""Rec"" ORDER BY count(*) DESC LIMIT 120
                                                    )
                                                    )
                                                    LIMIT 100;").ToList();
                }
            }

            return recommendations;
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
