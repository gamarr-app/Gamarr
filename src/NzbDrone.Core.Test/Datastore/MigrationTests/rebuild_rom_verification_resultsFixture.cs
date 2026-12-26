using System;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.MigrationTests
{
    [TestFixture]
    public class rebuild_rom_verification_resultsFixture : MigrationTest<rebuild_rom_verification_results>
    {
        [Test]
        public void should_drop_only_the_hashes_stored_for_zips()
        {
            var db = WithDapperMigrationTestDb(m =>
            {
                foreach (var name in new[] { "Game.ZIP", "Game.gba" })
                {
                    m.Insert.IntoTable("GameFiles").Row(new
                    {
                        GameId = 1,
                        Quality = "{}",
                        Size = 4,
                        DateAdded = DateTime.UtcNow,
                        Languages = "[]",
                        IndexerFlags = 0,
                        RelativePath = name
                    });
                }

                foreach (var gameFileId in new[] { 1, 2 })
                {
                    m.Insert.IntoTable("GameFileHashes").Row(new
                    {
                        GameFileId = gameFileId,
                        Size = 4,
                        LastModifiedUtcTicks = 1,
                        HashedAt = DateTime.UtcNow
                    });
                }
            });

            db.QuerySingle<int>("SELECT \"GameFileId\" FROM \"GameFileHashes\"").Should().Be(2);
        }
    }
}
