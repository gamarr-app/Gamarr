using System.IO;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class NotUnfinishedDownloadSpecificationFixture : CoreTest<NotUnfinishedDownloadSpecification>
    {
        private LocalGame _localGame;

        [SetUp]
        public void Setup()
        {
            _localGame = new LocalGame
            {
                Path = @"C:\Test\Unsorted\Outlaws".AsOsAgnostic()
            };
        }

        private void GivenFolderWith(string fileName)
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_localGame.Path))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_localGame.Path, true))
                  .Returns(new[] { Path.Combine(_localGame.Path, "setup.exe"), Path.Combine(_localGame.Path, fileName) });
        }

        [TestCase("fg-01.bin.download")]
        [TestCase("fg-01.bin.crdownload")]
        [TestCase("fg-01.bin.part")]
        [TestCase("fg-01.bin.aria2")]
        [TestCase("fg-01.bin.!qB")]
        [TestCase("fg-01.bin.!ut")]
        [TestCase("fg-01.bin.bc!")]
        public void should_reject_a_folder_holding_an_unfinished_file(string fileName)
        {
            GivenFolderWith(fileName);

            var decision = Subject.IsSatisfiedBy(_localGame, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.UnfinishedDownload);
        }

        [TestCase("fg-01.bin")]
        [TestCase("explosion.part")]
        [TestCase(".0a1b2c3d.parts")]
        public void should_accept_a_folder_of_finished_files(string fileName)
        {
            GivenFolderWith(fileName);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_a_single_unfinished_file()
        {
            _localGame.Path = @"C:\Test\Unsorted\Outlaws.iso.!qB".AsOsAgnostic();

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_accept_when_the_unfinished_file_is_ignored()
        {
            GivenFolderWith("fg-01.bin.download");

            Mocker.GetMock<IIgnoredExtensionService>()
                  .Setup(s => s.IsIgnored(It.Is<string>(p => p.EndsWith(".download"))))
                  .Returns(true);

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_file_already_in_the_game_folder()
        {
            GivenFolderWith("fg-01.bin.download");
            _localGame.ExistingFile = true;

            Subject.IsSatisfiedBy(_localGame, null).Accepted.Should().BeTrue();
        }
    }
}
