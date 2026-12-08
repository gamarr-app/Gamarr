using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.GameTests.GameMetadataRepositoryTests
{
    [TestFixture]

    public class GameMetadataRepositoryFixture : DbTest<GameMetadataRepository, GameMetadata>
    {
        private GameMetadataRepository _gameMetadataRepo;
        private List<GameMetadata> _metadataList;

        [SetUp]
        public void Setup()
        {
            _gameMetadataRepo = Mocker.Resolve<GameMetadataRepository>();
            _metadataList = Builder<GameMetadata>.CreateListOfSize(10).All().With(x => x.Id = 0).BuildList();
        }

        [Test]
        public void upsert_many_should_insert_list_of_new()
        {
            var updated = _gameMetadataRepo.UpsertMany(_metadataList);
            AllStoredModels.Should().HaveCount(_metadataList.Count);
            updated.Should().BeTrue();
        }

        [Test]
        public void should_store_platforms()
        {
            _metadataList[0].Platforms = new List<GamePlatform>
            {
                new GamePlatform { IgdbId = 6, Name = "PC (Microsoft Windows)", Family = PlatformFamily.PC },
                new GamePlatform { IgdbId = 130, Name = "Nintendo Switch", Family = PlatformFamily.NintendoSwitch }
            };

            _gameMetadataRepo.UpsertMany(_metadataList);

            var stored = AllStoredModels.Single(m => m.IgdbId == _metadataList[0].IgdbId);
            stored.Platforms.Should().Equal(_metadataList[0].Platforms);
        }

        [Test]
        public void upsert_many_should_upsert_existing_with_id_0()
        {
            var clone = _metadataList.JsonClone();
            var updated = _gameMetadataRepo.UpsertMany(clone);

            updated.Should().BeTrue();
            AllStoredModels.Should().HaveCount(_metadataList.Count);

            updated = _gameMetadataRepo.UpsertMany(_metadataList);
            updated.Should().BeFalse();
            AllStoredModels.Should().HaveCount(_metadataList.Count);
        }

        [Test]
        public void upsert_many_should_upsert_mixed_list_of_old_and_new()
        {
            var clone = _metadataList.Take(5).ToList().JsonClone();
            var updated = _gameMetadataRepo.UpsertMany(clone);

            updated.Should().BeTrue();
            AllStoredModels.Should().HaveCount(clone.Count);

            updated = _gameMetadataRepo.UpsertMany(_metadataList);
            updated.Should().BeTrue();
            AllStoredModels.Should().HaveCount(_metadataList.Count);
        }

        private static GameMetadata GivenMetadata(int igdbId, int steamAppId, int rawgId, string title)
        {
            return Builder<GameMetadata>.CreateNew()
                .With(x => x.Id = 0)
                .With(x => x.IgdbId = igdbId)
                .With(x => x.SteamAppId = steamAppId)
                .With(x => x.RawgId = rawgId)
                .With(x => x.Title = title)
                .Build();
        }

        [Test]
        public void upsert_many_should_store_two_rawg_only_games_separately()
        {
            // Both have igdbId 0 and steamAppId 0, which is "unknown" and must
            // not make them the same row.
            _gameMetadataRepo.UpsertMany(new List<GameMetadata>
            {
                GivenMetadata(0, 0, 100, "Rollcage"),
                GivenMetadata(0, 0, 200, "Another RAWG Game")
            });

            AllStoredModels.Should().HaveCount(2);
            AllStoredModels.Select(m => m.RawgId).Should().BeEquivalentTo(new[] { 100, 200 });
        }

        [Test]
        public void upsert_many_should_find_an_existing_rawg_only_game_by_its_rawg_id()
        {
            var original = GivenMetadata(0, 0, 100, "Rollcage");
            _gameMetadataRepo.UpsertMany(new List<GameMetadata> { original });

            var fetchedAgain = GivenMetadata(0, 0, 100, "Rollcage (updated)");
            _gameMetadataRepo.UpsertMany(new List<GameMetadata> { fetchedAgain });

            AllStoredModels.Should().HaveCount(1);
            AllStoredModels.Single().Title.Should().Be("Rollcage (updated)");
            fetchedAgain.Id.Should().Be(original.Id);
        }

        [Test]
        public void upsert_many_should_not_overwrite_a_steam_game_with_a_rawg_only_one()
        {
            _gameMetadataRepo.UpsertMany(new List<GameMetadata> { GivenMetadata(0, 570, 100, "Dota 2") });

            _gameMetadataRepo.UpsertMany(new List<GameMetadata> { GivenMetadata(0, 0, 100, "Dota 2 (RAWG)") });

            AllStoredModels.Should().HaveCount(2);
            AllStoredModels.Should().ContainSingle(m => m.SteamAppId == 570 && m.Title == "Dota 2");
        }

        [Test]
        public void upsert_many_should_keep_the_row_when_a_rawg_only_game_learns_a_steam_id()
        {
            _gameMetadataRepo.UpsertMany(new List<GameMetadata> { GivenMetadata(0, 0, 100, "Rollcage") });

            var stored = AllStoredModels.Single();
            stored.SteamAppId = 12345;

            _gameMetadataRepo.UpsertMany(new List<GameMetadata> { stored });

            AllStoredModels.Should().HaveCount(1);
            AllStoredModels.Single().SteamAppId.Should().Be(12345);
            AllStoredModels.Single().Id.Should().Be(stored.Id);
        }

        [Test]
        public void upsert_many_should_update_a_stored_row_in_place_not_a_sibling_with_the_same_steam_id()
        {
            // One row per platform entry of the same title (#150) shares ids
            var first = _gameMetadataRepo.Insert(GivenMetadata(0, 570, 0, "Dota 2"));
            var second = _gameMetadataRepo.Insert(GivenMetadata(0, 570, 0, "Dota 2"));

            second.Title = "Dota 2 (refreshed)";
            _gameMetadataRepo.UpsertMany(new List<GameMetadata> { second });

            AllStoredModels.Should().HaveCount(2);
            AllStoredModels.Single(m => m.Id == first.Id).Title.Should().Be("Dota 2");
            AllStoredModels.Single(m => m.Id == second.Id).Title.Should().Be("Dota 2 (refreshed)");
        }
    }
}
