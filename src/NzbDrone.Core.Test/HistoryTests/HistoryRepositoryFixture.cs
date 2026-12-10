using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.History;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Games;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.HistoryTests
{
    [TestFixture]
    public class HistoryRepositoryFixture : DbTest<HistoryRepository, GameHistory>
    {
        private Game _game1;
        private Game _game2;

        [SetUp]
        public void Setup()
        {
            _game1 = Builder<Game>.CreateNew()
                                    .With(s => s.Id = 7)
                                    .Build();

            _game2 = Builder<Game>.CreateNew()
                                    .With(s => s.Id = 8)
                                    .Build();
        }

        [Test]
        public void should_read_write_dictionary()
        {
            var history = Builder<GameHistory>.CreateNew()
                .With(c => c.Quality = new QualityModel())
                .With(c => c.Languages = new List<Language>())
                .BuildNew();

            history.Data.Add("key1", "value1");
            history.Data.Add("key2", "value2");

            Subject.Insert(history);

            StoredModel.Data.Should().HaveCount(2);
        }

        [Test]
        public void should_read_stored_data_by_the_name_it_was_added_under()
        {
            var history = Builder<GameHistory>.CreateNew()
                .With(c => c.Quality = new QualityModel())
                .With(c => c.Languages = new List<Language>())
                .BuildNew();

            history.Data.Add("FileId", "12");

            Subject.Insert(history);

            StoredModel.Data.GetValueOrDefault("FileId").Should().Be("12");
            StoredModel.Data.GetValueOrDefault("fileId").Should().Be("12");
        }

        [Test]
        public void should_get_download_history()
        {
            var historyBluray = Builder<GameHistory>.CreateNew()
                .With(c => c.Quality = new QualityModel(Quality.GOG))
                .With(c => c.Languages = new List<Language> { Language.English })
                .With(c => c.GameId = 12)
                .With(c => c.EventType = GameHistoryEventType.Grabbed)
                .BuildNew();

            var historyDvd = Builder<GameHistory>.CreateNew()
                .With(c => c.Quality = new QualityModel(Quality.Scene))
                .With(c => c.Languages = new List<Language> { Language.English })
                .With(c => c.GameId = 12)
                .With(c => c.EventType = GameHistoryEventType.Grabbed)
             .BuildNew();

            Subject.Insert(historyBluray);
            Subject.Insert(historyDvd);

            var downloadHistory = Subject.FindDownloadHistory(12, new QualityModel(Quality.GOG));

            downloadHistory.Should().HaveCount(1);
        }

        [Test]
        public void should_page_with_event_type_filter()
        {
            // Regression for GET /api/v3/history?eventType=N, which returned a 500.
            // The controller builds an int[] Contains filter, and int[] binds to the
            // static Enumerable.Contains overload, so the list argument arrives wrapped
            // in a conversion node. The where-clause builder assumed a bare
            // MemberExpression and threw a NullReferenceException while building the
            // WHERE clause, before any SQL was executed.
            var eventTypes = new[] { (int)GameHistoryEventType.GrabFailed };

            var pagingSpec = new PagingSpec<GameHistory>
            {
                Page = 1,
                PageSize = 10,
                SortKey = "date",
                SortDirection = SortDirection.Descending
            };

            pagingSpec.FilterExpressions.Add(h => eventTypes.Contains((int)h.EventType));

            var result = Subject.GetPaged(pagingSpec, null, null);

            result.Records.Should().NotBeNull();
        }

        [Test]
        public void should_page_with_game_id_filter()
        {
            var gameIds = new[] { _game1.Id, _game2.Id };

            var pagingSpec = new PagingSpec<GameHistory>
            {
                Page = 1,
                PageSize = 10,
                SortKey = "date",
                SortDirection = SortDirection.Descending
            };

            pagingSpec.FilterExpressions.Add(h => gameIds.Contains(h.GameId));

            var result = Subject.GetPaged(pagingSpec, null, null);

            result.Records.Should().NotBeNull();
        }
    }
}
