using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class NotMultiPartSpecificationFixture : CoreTest<NotMultiPartSpecification>
    {
        private LocalGame _localGame;

        [SetUp]
        public void Setup()
        {
            _localGame = new LocalGame
            {
                Path = @"C:\Test\Downloaded\somegame.avi".AsOsAgnostic()
            };
        }

        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\x.men.2018.avi"
        })]
        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\Captain.Phillips.2013.MULTi.1080p.BluRay.x264-LOST\lost-captainphillips.2013.1080p.mkv"
        })]
        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\Harry.Potter.And.The.Deathly.Hallows.Part.1.2010.1080p.BluRay.x264-EbP\Harry.Potter.And.The.Deathly.Hallows.Part.1.2010.1080p.BluRay.x264-EbP.mkv"
        })]
        public void should_be_accepted_for_legitimate_files(object[] paths)
        {
            _localGame.Path = paths.First().ToString().AsOsAgnostic();

            var filePaths = paths.Cast<string>().Select(x => x.AsOsAgnostic()).ToArray();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_localGame.Path.GetParentPath(), false))
                  .Returns(filePaths);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\Bad Boys (2006) part1.mkv",
            @"C:\Test\Downloaded\Bad Boys (2006) part2.mkv"
        })]

        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\Bad Boys (2006) pt1.mkv",
            @"C:\Test\Downloaded\Bad Boys (2006) pt2.mkv"
        })]
        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\Bad Boys (2006) P1.mkv",
            @"C:\Test\Downloaded\Bad Boys (2006) P2.mkv"
        })]
        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\blah blah - cd 1.mvk",
            @"C:\Test\Downloaded\blah blah - cd 2.mvk"
        })]
        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\blah blah - dvd a.mvk",
            @"C:\Test\Downloaded\blah blah - dvd b.mvk"
        })]
        public void should_be_rejected_for_multi_part_files(object[] paths)
        {
            _localGame.Path = paths.First().ToString().AsOsAgnostic();

            var filePaths = paths.Cast<string>().Select(x => x.AsOsAgnostic()).ToArray();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_localGame.Path.GetParentPath(), false))
                  .Returns(filePaths);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_not_take_the_volumes_of_one_archive_for_a_multi_part_game()
        {
            // Game.part01.rar and Game.part02.rar are one archive, extracted
            // together; they are not disc 1 and disc 2.
            var paths = new[]
            {
                @"C:\Test\Downloaded\Lingo (2021)\Lingo.part01.rar".AsOsAgnostic(),
                @"C:\Test\Downloaded\Lingo (2021)\Lingo.part02.rar".AsOsAgnostic()
            };

            _localGame.Path = paths.First();
            _localGame.ArchiveInspection = new GameArchiveInspection { ArchivePath = paths.First(), Volumes = paths.ToList(), ExtractWholeArchive = true };

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_localGame.Path.GetParentPath(), false))
                  .Returns(paths);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\blah blah - cd a.mvk",
            @"C:\Test\Downloaded\blah blah - cd 2.mvk"
        })]
        public void should_not_reject_if_multi_part_schemes_mixed(object[] paths)
        {
            _localGame.Path = paths.First().ToString().AsOsAgnostic();

            var filePaths = paths.Cast<string>().Select(x => x.AsOsAgnostic()).ToArray();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_localGame.Path.GetParentPath(), false))
                  .Returns(filePaths);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [TestCase(new object[]
        {
            @"C:\Test\Downloaded\blah blah - cd a.mvk",
            @"C:\Test\Downloaded\ping pong - cd b.mvk"
        })]
        public void should_not_reject_if_file_names_mixed(object[] paths)
        {
            _localGame.Path = paths.First().ToString().AsOsAgnostic();

            var filePaths = paths.Cast<string>().Select(x => x.AsOsAgnostic()).ToArray();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_localGame.Path.GetParentPath(), false))
                  .Returns(filePaths);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }
    }
}
