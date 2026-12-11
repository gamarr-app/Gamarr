using System;
using System.Collections.Generic;
using System.Data;
using System.Text.Json;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    // A game file scored for custom formats on the short name it was downloaded
    // under (a torrent's folder name) reads as having none of the formats the
    // very release it came from was graded with, so any release looked like an
    // upgrade over it and a game could be grabbed again and again (#298). The
    // file now remembers the title it was grabbed as.
    //
    // Files imported before this column existed are healed from history: the
    // import event records the id of the file it created and the download it
    // came from, and the grab event of that same download and game holds the
    // title. A file with no such pair (found by a scan, imported by hand, its
    // history pruned) keeps a null title and is scored on its own names, as
    // before.
    [Migration(22)]
    public class add_game_file_grab_title : NzbDroneMigrationBase
    {
        private const int GrabbedEventType = 1;
        private const int DownloadFolderImportedEventType = 3;

        protected override void MainDbUpgrade()
        {
            Alter.Table("GameFiles")
                 .AddColumn("GrabTitle").AsString().Nullable();

            Execute.WithConnection(BackfillFromHistory);
        }

        private static void BackfillFromHistory(IDbConnection conn, IDbTransaction tran)
        {
            var grabs = new List<HistoryRow>();
            var imports = new List<HistoryRow>();

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tran;

                // Rows are read oldest first. The Id grows with the insert, which
                // is what orders a grab before the import of its download without
                // depending on how either engine hands back the Date column.
                cmd.CommandText = "SELECT \"Id\", \"GameId\", \"DownloadId\", \"EventType\", \"SourceTitle\", \"Data\" " +
                                  "FROM \"History\" " +
                                  "WHERE \"DownloadId\" IS NOT NULL AND \"EventType\" IN (" + GrabbedEventType + ", " + DownloadFolderImportedEventType + ") " +
                                  "ORDER BY \"Id\"";

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (reader.IsDBNull(2))
                        {
                            continue;
                        }

                        var row = new HistoryRow
                        {
                            Id = Convert.ToInt64(reader.GetValue(0)),
                            GameId = Convert.ToInt32(reader.GetValue(1)),
                            DownloadId = reader.GetString(2),
                            SourceTitle = reader.IsDBNull(4) ? null : reader.GetString(4),
                            Data = reader.IsDBNull(5) ? null : reader.GetString(5)
                        };

                        if (Convert.ToInt32(reader.GetValue(3)) == GrabbedEventType)
                        {
                            grabs.Add(row);
                        }
                        else
                        {
                            imports.Add(row);
                        }
                    }
                }
            }

            var titles = new List<(int FileId, int GameId, string Title)>();

            foreach (var import in imports)
            {
                var fileId = ReadFileId(import.Data);

                if (fileId <= 0)
                {
                    continue;
                }

                // The latest grab of this download for this game before the import.
                // A download grabbed for another game says nothing about this file.
                HistoryRow grab = null;

                foreach (var candidate in grabs)
                {
                    if (candidate.Id < import.Id &&
                        candidate.GameId == import.GameId &&
                        string.Equals(candidate.DownloadId, import.DownloadId, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(candidate.SourceTitle))
                    {
                        grab = candidate;
                    }
                }

                if (grab != null)
                {
                    titles.Add((fileId, import.GameId, grab.SourceTitle));
                }
            }

            foreach (var (fileId, gameId, title) in titles)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = "UPDATE \"GameFiles\" SET \"GrabTitle\" = @title WHERE \"Id\" = @id AND \"GameId\" = @gameId AND \"GrabTitle\" IS NULL";
                    AddParameter(cmd, "@title", title);
                    AddParameter(cmd, "@id", fileId);
                    AddParameter(cmd, "@gameId", gameId);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        // The key is written "FileId" and stored camelCased; either spelling is read.
        private static int ReadFileId(string data)
        {
            if (string.IsNullOrWhiteSpace(data))
            {
                return 0;
            }

            try
            {
                using (var document = JsonDocument.Parse(data))
                {
                    if (document.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        return 0;
                    }

                    foreach (var property in document.RootElement.EnumerateObject())
                    {
                        if (!string.Equals(property.Name, "fileId", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (property.Value.ValueKind == JsonValueKind.String && int.TryParse(property.Value.GetString(), out var fromString))
                        {
                            return fromString;
                        }

                        if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out var fromNumber))
                        {
                            return fromNumber;
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // A history payload that is not JSON names no file.
            }

            return 0;
        }

        private static void AddParameter(IDbCommand cmd, string name, object value)
        {
            var parameter = cmd.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            cmd.Parameters.Add(parameter);
        }

        private class HistoryRow
        {
            public long Id { get; set; }
            public int GameId { get; set; }
            public string DownloadId { get; set; }
            public string SourceTitle { get; set; }
            public string Data { get; set; }
        }
    }
}
