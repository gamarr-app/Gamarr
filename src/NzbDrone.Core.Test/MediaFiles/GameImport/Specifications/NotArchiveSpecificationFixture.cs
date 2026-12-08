using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class NotArchiveSpecificationFixture : CoreTest<NotArchiveSpecification>
    {
        private LocalGame _localGame;

        [SetUp]
        public void Setup()
        {
            _localGame = new LocalGame
            {
                Path = @"C:\Test\Unsorted\Kirby (BlueRoms)\Kirby.xci".AsOsAgnostic(),
                Size = 100,
                Game = Builder<Game>.CreateNew().Build()
            };
        }

        private void GivenFile(string fileName)
        {
            _localGame.Path = (@"C:\Test\Unsorted\Kirby (BlueRoms)\" + fileName).AsOsAgnostic();
        }

        [TestCase("Kirby.7z")]
        [TestCase("Kirby.zip")]
        [TestCase("Kirby.rar")]
        public void should_reject_an_archive_that_was_not_inspected(string fileName)
        {
            GivenFile(fileName);

            var decision = Subject.IsSatisfiedBy(_localGame, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.ArchiveFile);
            decision.Message.Should().Contain("does not contain a single extractable game file");
        }

        [Test]
        public void should_accept_an_archive_with_an_inspected_game_file()
        {
            GivenFile("Kirby.7z");

            _localGame.ArchiveInspection = new GameArchiveInspection
            {
                ArchivePath = _localGame.Path,
                EntryName = "Kirby.xci",
                EntrySize = 7985954816
            };

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_an_archive_inspected_for_whole_archive_extraction()
        {
            // Lingo.rar: a PC payload with no ROM entry at all. Before this it
            // was rejected on every re-grab with "needs to be extracted
            // manually", which nobody ever did.
            GivenFile("Lingo.rar");

            _localGame.ArchiveInspection = new GameArchiveInspection
            {
                ArchivePath = _localGame.Path,
                EntryName = null,
                EntrySize = 34275328,
                ExtractWholeArchive = true
            };

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [TestCase("Kirby.7z.002")]
        [TestCase("Kirby.zip.001")]
        [TestCase("Kirby.part02.rar")]
        [TestCase("Kirby.r00")]
        [TestCase("Kirby.z01")]
        public void should_reject_a_volume_of_a_multi_volume_set_that_was_not_inspected(string fileName)
        {
            // Copied across on its own it would be a fragment nothing can read.
            GivenFile(fileName);

            var decision = Subject.IsSatisfiedBy(_localGame, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.ArchiveFile);
        }

        [Test]
        public void should_accept_a_multi_volume_set_that_was_inspected()
        {
            GivenFile("Kirby.part01.rar");

            _localGame.ArchiveInspection = new GameArchiveInspection
            {
                ArchivePath = _localGame.Path,
                EntrySize = 34275328,
                ExtractWholeArchive = true
            };

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [TestCase("Kirby.part01.rar")]
        [TestCase("Kirby.7z.001")]
        [TestCase("Kirby.rar")]
        [TestCase("")]
        public void should_reject_with_the_problem_the_archive_peek_found(string fileName)
        {
            // A folder-shaped release keeps its folder path: the problem is what
            // says it is an archive release at all.
            if (fileName.Length > 0)
            {
                GivenFile(fileName);
            }
            else
            {
                _localGame.Path = @"C:\Test\Unsorted\Kirby (BlueRoms)".AsOsAgnostic();
            }

            _localGame.ArchiveProblem = "Archive set 'Kirby.part01.rar' is incomplete, missing Kirby.part02.rar";

            var decision = Subject.IsSatisfiedBy(_localGame, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.ArchiveFile);
            decision.Message.Should().Be("Archive set 'Kirby.part01.rar' is incomplete, missing Kirby.part02.rar");
        }

        [TestCase("Kirby.xci")]
        [TestCase("Kirby.nsp")]
        [TestCase("Game.Title.iso")]
        [TestCase("Game.Title.bin.001")]
        public void should_accept_anything_that_is_not_an_archive(string fileName)
        {
            GivenFile(fileName);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_folder_shaped_release()
        {
            _localGame.Path = @"C:\Test\Unsorted\Kirby (BlueRoms)".AsOsAgnostic();

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }
    }
}
