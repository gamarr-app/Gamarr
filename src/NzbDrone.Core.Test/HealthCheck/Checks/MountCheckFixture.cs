using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Games;
using NzbDrone.Core.HealthCheck.Checks;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class MountCheckFixture : CoreTest<MountCheck>
    {
        private readonly string _gamePath = @"C:\Games\Game Title (2025)".AsOsAgnostic();
        private readonly string _otherGamePath = @"C:\Games\Other Game Title (2025)".AsOsAgnostic();
        private readonly string _readOnlyGamePath = @"D:\Games\Game Title (2025)".AsOsAgnostic();
        private readonly string _otherReadOnlyGamePath = @"D:\Games\Other Game Title (2025)".AsOsAgnostic();

        private IMount _writableMount;
        private IMount _readOnlyMount;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ILocalizationService>()
                  .Setup(s => s.GetLocalizedString(It.IsAny<string>()))
                  .Returns("Mount containing a game path is mounted read-only: ");

            _writableMount = CreateMount("/dev/sda1", @"C:\".AsOsAgnostic(), false);
            _readOnlyMount = CreateMount("/dev/sdb1", @"D:\".AsOsAgnostic(), true);

            GivenGames();
        }

        private static IMount CreateMount(string name, string rootDirectory, bool? readOnly)
        {
            var options = readOnly.HasValue
                ? new MountOptions(new Dictionary<string, string> { { readOnly.Value ? "ro" : "rw", string.Empty } })
                : null;

            var mount = new Mock<IMount>();
            mount.SetupGet(s => s.Name).Returns(name);
            mount.SetupGet(s => s.RootDirectory).Returns(rootDirectory);
            mount.SetupGet(s => s.MountOptions).Returns(options);

            return mount.Object;
        }

        private void GivenGames(params (string Path, IMount Mount)[] games)
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.AllGamePaths())
                  .Returns(games.Select((s, i) => (Id: i + 1, s.Path)).ToDictionary(s => s.Id, s => s.Path));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetMountsForPaths(It.IsAny<HashSet<string>>()))
                  .Returns(games.ToDictionary(s => s.Path, s => s.Mount));
        }

        [Test]
        public void should_return_ok_when_there_are_no_games()
        {
            Subject.Check().ShouldBeOk();
        }

        [Test]
        public void should_return_ok_when_games_are_on_writable_mounts()
        {
            GivenGames((_gamePath, _writableMount), (_otherGamePath, _writableMount));

            Subject.Check().ShouldBeOk();
        }

        [Test]
        public void should_return_ok_when_mount_of_game_is_unknown()
        {
            GivenGames((_gamePath, null));

            Subject.Check().ShouldBeOk();
        }

        [Test]
        public void should_return_ok_when_mount_options_of_game_are_unknown()
        {
            GivenGames((_gamePath, CreateMount("/dev/sda1", @"C:\".AsOsAgnostic(), null)));

            Subject.Check().ShouldBeOk();
        }

        [Test]
        public void should_return_error_when_game_is_on_read_only_mount()
        {
            GivenGames((_gamePath, _writableMount), (_readOnlyGamePath, _readOnlyMount));

            Subject.Check().ShouldBeError($"/dev/sdb1 ({_readOnlyGamePath})", "game-mount-ro");
        }

        [Test]
        public void should_list_read_only_mount_once_with_the_path_of_its_first_game()
        {
            GivenGames((_readOnlyGamePath, _readOnlyMount), (_otherReadOnlyGamePath, _readOnlyMount));

            var result = Subject.Check();

            result.ShouldBeError($"read-only: /dev/sdb1 ({_readOnlyGamePath})");
            result.Message.Should().NotContain(_otherReadOnlyGamePath);
        }

        [Test]
        public void should_get_the_mounts_of_all_game_paths_at_once()
        {
            GivenGames((_gamePath, _writableMount), (_otherGamePath, _writableMount), (_readOnlyGamePath, _readOnlyMount));

            Subject.Check();

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetMountsForPaths(It.Is<HashSet<string>>(p => p.SetEquals(new[] { _gamePath, _otherGamePath, _readOnlyGamePath }))), Times.Once());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetMount(It.IsAny<string>()), Times.Never());
        }
    }
}
