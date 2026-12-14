using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Games;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore
{
    [TestFixture]
    public class WhereBuilderPostgresFixture : CoreTest
    {
        private WhereBuilderPostgres _subject;

        [OneTimeSetUp]
        public void MapTables()
        {
            // Generate table mapping
            Mocker.Resolve<DbFactory>();
        }

        private WhereBuilderPostgres Where(Expression<Func<Game, bool>> filter)
        {
            return new WhereBuilderPostgres(filter, true, 0);
        }

        private WhereBuilderPostgres WhereMeta(Expression<Func<GameMetadata, bool>> filter)
        {
            return new WhereBuilderPostgres(filter, true, 0);
        }

        [Test]
        public void postgres_where_equal_const()
        {
            _subject = Where(x => x.Id == 10);

            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = @Clause1_P1)");
            _subject.Parameters.Get<int>("Clause1_P1").Should().Be(10);
        }

        [Test]
        public void postgres_where_equal_variable()
        {
            var id = 10;
            _subject = Where(x => x.Id == id);

            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = @Clause1_P1)");
            _subject.Parameters.Get<int>("Clause1_P1").Should().Be(id);
        }

        [Test]
        public void postgres_where_equal_property()
        {
            var game = new Game { Id = 10 };
            _subject = Where(x => x.Id == game.Id);

            _subject.Parameters.ParameterNames.Should().HaveCount(1);
            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = @Clause1_P1)");
            _subject.Parameters.Get<int>("Clause1_P1").Should().Be(game.Id);
        }

        [Test]
        public void postgres_where_equal_joined_property()
        {
            _subject = Where(x => x.QualityProfile.Id == 1);

            _subject.Parameters.ParameterNames.Should().HaveCount(1);
            _subject.ToString().Should().Be($"(\"QualityProfiles\".\"Id\" = @Clause1_P1)");
            _subject.Parameters.Get<int>("Clause1_P1").Should().Be(1);
        }

        [Test]
        public void postgres_where_throws_without_concrete_condition_if_requiresConcreteCondition()
        {
            Expression<Func<Game, Game, bool>> filter = (x, y) => x.Id == y.Id;
            _subject = new WhereBuilderPostgres(filter, true, 0);
            Assert.Throws<InvalidOperationException>(() => _subject.ToString());
        }

        [Test]
        public void postgres_where_allows_abstract_condition_if_not_requiresConcreteCondition()
        {
            Expression<Func<Game, Game, bool>> filter = (x, y) => x.Id == y.Id;
            _subject = new WhereBuilderPostgres(filter, false, 0);
            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = \"Games\".\"Id\")");
        }

        [Test]
        public void postgres_where_string_is_null()
        {
            _subject = WhereMeta(x => x.CleanTitle == null);

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" IS NULL)");
        }

        [Test]
        public void postgres_where_string_is_null_value()
        {
            string cleanTitle = null;
            _subject = WhereMeta(x => x.CleanTitle == cleanTitle);

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" IS NULL)");
        }

        [Test]
        public void postgres_where_equal_null_property()
        {
            var game = new GameMetadata { CleanTitle = null };
            _subject = WhereMeta(x => x.CleanTitle == game.CleanTitle);

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" IS NULL)");
        }

        [Test]
        public void postgres_where_column_contains_string()
        {
            var test = "small";
            _subject = WhereMeta(x => x.CleanTitle.Contains(test));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" ILIKE '%' || @Clause1_P1 || '%')");
            _subject.Parameters.Get<string>("Clause1_P1").Should().Be(test);
        }

        [Test]
        public void postgres_where_string_contains_column()
        {
            var test = "small";
            _subject = WhereMeta(x => test.Contains(x.CleanTitle));

            _subject.ToString().Should().Be($"(@Clause1_P1 ILIKE '%' || \"GameMetadata\".\"CleanTitle\" || '%')");
            _subject.Parameters.Get<string>("Clause1_P1").Should().Be(test);
        }

        [Test]
        public void postgres_where_column_starts_with_string()
        {
            var test = "small";
            _subject = WhereMeta(x => x.CleanTitle.StartsWith(test));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" ILIKE @Clause1_P1 || '%')");
            _subject.Parameters.Get<string>("Clause1_P1").Should().Be(test);
        }

        [Test]
        public void postgres_where_column_ends_with_string()
        {
            var test = "small";
            _subject = WhereMeta(x => x.CleanTitle.EndsWith(test));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" ILIKE '%' || @Clause1_P1)");
            _subject.Parameters.Get<string>("Clause1_P1").Should().Be(test);
        }

        [Test]
        public void postgres_where_in_list()
        {
            var list = new List<int> { 1, 2, 3 };
            _subject = Where(x => list.Contains(x.Id));

            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = ANY (('{{1, 2, 3}}')))");
        }

        [Test]
        public void postgres_where_in_list_2()
        {
            var list = new List<int> { 1, 2, 3 };
            _subject = WhereMeta(x => x.CleanTitle == "test" && list.Contains(x.Id));

            _subject.ToString().Should().Be($"((\"GameMetadata\".\"CleanTitle\" = @Clause1_P1) AND (\"GameMetadata\".\"Id\" = ANY (('{{1, 2, 3}}'))))");
        }

        [Test]
        public void postgres_where_in_string_list()
        {
            var list = new List<string> { "first", "second", "third" };

            _subject = WhereMeta(x => list.Contains(x.CleanTitle));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" = ANY (@Clause1_P1))");
        }

        [Test]
        public void enum_as_int()
        {
            _subject = WhereMeta(x => x.Status == GameStatusType.Announced);

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"Status\" = @Clause1_P1)");
        }

        [Test]
        public void enum_in_list()
        {
            var allowed = new List<GameStatusType> { GameStatusType.Announced, GameStatusType.EarlyAccess };
            _subject = WhereMeta(x => allowed.Contains(x.Status));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"Status\" = ANY (('{{{(int)GameStatusType.Announced}, {(int)GameStatusType.EarlyAccess}}}')))");
            _subject.Parameters.ParameterNames.Should().BeEmpty();
        }

        [Test]
        public void enum_in_array()
        {
            var allowed = new GameStatusType[] { GameStatusType.Announced, GameStatusType.EarlyAccess };
            _subject = WhereMeta(x => allowed.Contains(x.Status));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"Status\" = ANY (('{{{(int)GameStatusType.Announced}, {(int)GameStatusType.EarlyAccess}}}')))");
            _subject.Parameters.ParameterNames.Should().BeEmpty();
        }

        [Test]
        public void where_in_int_array()
        {
            var list = new int[] { 1, 2, 3 };
            _subject = Where(x => list.Contains(x.Id));

            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = ANY (('{{1, 2, 3}}')))");

            _subject.Parameters.ParameterNames.Should().BeEmpty();
        }

        [Test]
        public void where_in_int_array_with_cast_member()
        {
            var eventTypes = new int[] { 1, 4 };
            _subject = WhereMeta(x => eventTypes.Contains((int)x.Status));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"Status\" = ANY (('{{1, 4}}')))");

            _subject.Parameters.ParameterNames.Should().BeEmpty();
        }

        [Test]
        public void where_in_empty_int_array()
        {
            var list = Array.Empty<int>();
            _subject = Where(x => list.Contains(x.Id));

            _subject.ToString().Should().Be($"(1 = 0)");
        }

        [Test]
        public void where_in_empty_int_list()
        {
            var list = new List<int>();
            _subject = Where(x => list.Contains(x.Id));

            _subject.ToString().Should().Be($"(1 = 0)");
        }

        [Test]
        public void where_in_long_array()
        {
            var list = new long[] { 1, 2, 3 };
            _subject = Where(x => list.Contains((long)x.Id));

            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = ANY (@Clause1_P1))");
        }

        [Test]
        public void where_in_nullable_int_array()
        {
            var list = new int?[] { 1, 2 };
            _subject = WhereMeta(x => list.Contains(x.SecondaryYear));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"SecondaryYear\" = ANY (@Clause1_P1))");
        }

        [Test]
        public void where_in_int_hashset()
        {
            var set = new HashSet<int> { 1, 2, 3 };
            _subject = Where(x => set.Contains(x.Id));

            _subject.ToString().Should().Be($"(\"Games\".\"Id\" = ANY (('{{1, 2, 3}}')))");
            _subject.Parameters.ParameterNames.Should().BeEmpty();
        }

        [Test]
        public void where_in_enum_hashset()
        {
            var set = new HashSet<GameStatusType> { GameStatusType.Announced };
            _subject = WhereMeta(x => set.Contains(x.Status));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"Status\" = ANY (('{{{(int)GameStatusType.Announced}}}')))");
            _subject.Parameters.ParameterNames.Should().BeEmpty();
        }

        [Test]
        public void where_in_empty_enum_hashset()
        {
            var set = new HashSet<GameStatusType>();
            _subject = WhereMeta(x => set.Contains(x.Status));

            _subject.ToString().Should().Be($"(1 = 0)");
        }

        [Test]
        public void where_in_string_hashset_is_passed_as_array()
        {
            var set = new HashSet<string> { "first" };
            _subject = WhereMeta(x => set.Contains(x.CleanTitle));

            _subject.ToString().Should().Be($"(\"GameMetadata\".\"CleanTitle\" = ANY (@Clause1_P1))");
            _subject.Parameters.Get<object>("Clause1_P1").Should().BeOfType<string[]>();
        }
    }
}
