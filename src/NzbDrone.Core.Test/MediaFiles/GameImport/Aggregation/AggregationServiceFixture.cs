using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation.Aggregators;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Aggregation
{
    [TestFixture]
    public class AggregationServiceFixture : CoreTest<AggregationService>
    {
        private LocalGame _localGame;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IEnumerable<IAggregateLocalGame>>(new List<IAggregateLocalGame>());

            _localGame = new LocalGame
            {
                Path = @"C:\Test\Unsorted\Lingo (2021)\Lingo.part01.rar".AsOsAgnostic(),
                FileGameInfo = new ParsedGameInfo()
            };

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(It.IsAny<string>()))
                  .Returns(10240);
        }

        [Test]
        public void should_size_a_plain_file_from_the_disk()
        {
            Subject.Augment(_localGame, null).Size.Should().Be(10240);
        }

        [Test]
        public void should_keep_the_uncompressed_size_of_an_archive_release()
        {
            // The archive peek already worked out what will be written; the file
            // on disk is the compressed first volume, and sizing the import from
            // it would understate the free space it needs.
            _localGame.Size = 7985954816;
            _localGame.ArchiveInspection = new GameArchiveInspection
            {
                ArchivePath = _localGame.Path,
                EntrySize = 7985954816,
                ExtractWholeArchive = true
            };

            Subject.Augment(_localGame, null).Size.Should().Be(7985954816);
        }
    }
}
