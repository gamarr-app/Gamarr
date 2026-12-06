using System;
using System.Collections.Generic;
using System.Data;
using FluentMigrator;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    // Root folders saved with a trailing or doubled separator (for example
    // "/media/roms/Switch 2//") produced game paths like "/media/roms/Switch 2//Game".
    // Those are now canonicalised when written, but rows already stored keep
    // their spelling, and Games.Path is matched verbatim by FindByPath and the
    // duplicate-path check, so a canonical lookup would miss them. Only
    // Games.Path is touched: root folder rows are matched raw elsewhere.
    [Migration(21)]
    public class clean_stored_paths : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Execute.WithConnection(CleanGames);
        }

        private static void CleanGames(IDbConnection conn, IDbTransaction tran)
        {
            var dirty = new List<(long Id, string Clean)>();

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tran;
                cmd.CommandText = "SELECT \"Id\", \"Path\" FROM \"Games\"";

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (reader.IsDBNull(1))
                        {
                            continue;
                        }

                        var path = reader.GetString(1);
                        var clean = path.CollapseSeparators();

                        if (clean.IsNotNullOrWhiteSpace() && clean != path)
                        {
                            dirty.Add((Convert.ToInt64(reader.GetValue(0)), clean));
                        }
                    }
                }
            }

            foreach (var (id, clean) in dirty)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = "UPDATE \"Games\" SET \"Path\" = @path WHERE \"Id\" = @id";
                    AddParameter(cmd, "@path", clean);
                    AddParameter(cmd, "@id", id);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void AddParameter(IDbCommand cmd, string name, object value)
        {
            var parameter = cmd.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            cmd.Parameters.Add(parameter);
        }
    }
}
