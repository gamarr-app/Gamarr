using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class GameFileRecyclerFixture
    {
        private readonly string _rootFolder = @"C:\Games".AsOsAgnostic();
        private readonly string _path = @"C:\Games\Hades\Updates\v1.5".AsOsAgnostic();
        private readonly string _parent = @"C:\Games\Hades\Updates".AsOsAgnostic();

        private Mock<IDiskProvider> _diskProvider;
        private Mock<IRecycleBinProvider> _recycleBin;

        [SetUp]
        public void Setup()
        {
            _diskProvider = new Mock<IDiskProvider>();
            _recycleBin = new Mock<IRecycleBinProvider>();

            _diskProvider.Setup(s => s.GetParentFolder(_path)).Returns(_parent);
        }

        [Test]
        public void should_send_a_file_to_the_recycle_bin_under_its_folder_relative_to_the_root()
        {
            _diskProvider.Setup(s => s.FileExists(_path)).Returns(true);
            var subfolder = _rootFolder.GetRelativePathOrEmpty(_parent);
            _recycleBin.Setup(s => s.DeleteFile(_path, subfolder)).Returns("recycled");

            var kind = GameFileRecycler.Recycle(_diskProvider.Object, _recycleBin.Object, _rootFolder, _path, out var recycleBinPath);

            subfolder.Should().NotBeEmpty();
            kind.Should().Be(RecycledPathKind.File);
            recycleBinPath.Should().Be("recycled");
            _recycleBin.Verify(s => s.DeleteFolder(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_send_a_folder_to_the_recycle_bin_when_the_path_is_a_directory()
        {
            // FileExists is false for a directory, which is how an update or DLC folder
            // used to be left on disk with its row deleted (#215).
            _diskProvider.Setup(s => s.FolderExists(_path)).Returns(true);

            var kind = GameFileRecycler.Recycle(_diskProvider.Object, _recycleBin.Object, _rootFolder, _path, out var recycleBinPath);

            kind.Should().Be(RecycledPathKind.Folder);
            recycleBinPath.Should().BeNull();
            _recycleBin.Verify(s => s.DeleteFolder(_path), Times.Once());
            _recycleBin.Verify(s => s.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_recycle_nothing_when_the_path_is_gone()
        {
            var kind = GameFileRecycler.Recycle(_diskProvider.Object, _recycleBin.Object, _rootFolder, _path, out var recycleBinPath);

            kind.Should().Be(RecycledPathKind.Missing);
            recycleBinPath.Should().BeNull();
            _recycleBin.Verify(s => s.DeleteFolder(It.IsAny<string>()), Times.Never());
            _recycleBin.Verify(s => s.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
        }
    }
}
