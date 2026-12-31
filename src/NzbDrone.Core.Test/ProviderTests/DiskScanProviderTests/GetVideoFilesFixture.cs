using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ProviderTests.DiskScanProviderTests
{
    public class GetVideoFilesFixture : CoreTest<DiskScanService>
    {
        private string[] _fileNames;

        [SetUp]
        public void Setup()
        {
            _fileNames = new[]
                        {
                            @"Game1.iso",
                            @"Game2.exe",
                            @"Game3.rar",
                            @"Game4.zip",
                            @"Mario Kart DS.nds",
                            @"Pokemon Emerald.gba",
                            @"readme.txt",
                            @"game"
                        };
        }

        private IEnumerable<string> GetFiles(string folder, string subFolder = "")
        {
            return _fileNames.Select(f => Path.Combine(folder, subFolder, f));
        }

        private void GivenFiles(IEnumerable<string> files)
        {
            var filesToReturn = files.ToArray();
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(It.IsAny<string>(), true))
                  .Returns(filesToReturn);
        }

        [Test]
        public void should_leave_out_files_with_an_ignored_extension()
        {
            GivenFiles(GetFiles(@"C:\Test\"));

            Mocker.GetMock<IIgnoredExtensionService>()
                  .Setup(s => s.IsIgnored(It.IsAny<string>()))
                  .Returns<string>(p => Path.GetExtension(p) == ".zip" || Path.GetExtension(p) == ".txt");

            var video = Subject.GetVideoFiles(@"C:\Test\").Select(Path.GetFileName).ToList();
            var other = Subject.GetNonVideoFiles(@"C:\Test\").Select(Path.GetFileName).ToList();

            video.Should().NotContain("Game4.zip");
            video.Should().Contain("Game1.iso");
            other.Should().NotContain("readme.txt");
        }

        [Test]
        public void should_treat_a_missing_folder_as_empty()
        {
            // A game that was just added has no folder yet; the enumerator throws
            // DirectoryNotFoundException for it.
            var path = @"C:\Test\Missing\".AsOsAgnostic();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(path, It.IsAny<bool>()))
                  .Throws<DirectoryNotFoundException>();

            Subject.GetVideoFiles(path).Should().BeEmpty();
            Subject.GetNonVideoFiles(path).Should().BeEmpty();
        }

        [Test]
        public void should_not_swallow_other_enumeration_errors()
        {
            var path = @"C:\Test\Denied\".AsOsAgnostic();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(path, It.IsAny<bool>()))
                  .Throws<UnauthorizedAccessException>();

            Assert.Throws<UnauthorizedAccessException>(() => Subject.GetVideoFiles(path));
        }

        [Test]
        public void should_check_all_directories()
        {
            var path = @"C:\Test\";

            Subject.GetVideoFiles(path);

            Mocker.GetMock<IDiskProvider>().Verify(s => s.GetFiles(path, true), Times.Once());
            Mocker.GetMock<IDiskProvider>().Verify(s => s.GetFiles(path, false), Times.Never());
        }

        [Test]
        public void should_check_all_directories_when_allDirectories_is_true()
        {
            var path = @"C:\Test\";

            Subject.GetVideoFiles(path, true);

            Mocker.GetMock<IDiskProvider>().Verify(s => s.GetFiles(path, true), Times.Once());
            Mocker.GetMock<IDiskProvider>().Verify(s => s.GetFiles(path, false), Times.Never());
        }

        [Test]
        public void should_check_top_level_directory_only_when_allDirectories_is_false()
        {
            var path = @"C:\Test\";

            Subject.GetVideoFiles(path, false);

            Mocker.GetMock<IDiskProvider>().Verify(s => s.GetFiles(path, true), Times.Never());
            Mocker.GetMock<IDiskProvider>().Verify(s => s.GetFiles(path, false), Times.Once());
        }

        [Test]
        public void should_return_video_files_only()
        {
            var path = @"C:\Test\";
            GivenFiles(GetFiles(path));

            Subject.GetVideoFiles(path).Should().HaveCount(6);
        }

        [Test]
        public void should_return_the_first_volume_of_a_multi_volume_archive_only()
        {
            var path = @"C:\Test\";
            var names = new[]
            {
                "Game.part01.rar", "Game.part02.rar", "Game.part03.rar",
                "Old.rar", "Old.r00", "Old.r01",
                "Split.7z.001", "Split.7z.002",
                "Span.zip", "Span.z01",
                "Lone.rar", "Game1.iso", "Game.sfv", "Game.nfo"
            };

            GivenFiles(names.Select(n => Path.Combine(path, n)));

            Subject.GetVideoFiles(path).Select(Path.GetFileName)
                   .Should().BeEquivalentTo("Game.part01.rar", "Old.rar", "Split.7z.001", "Span.zip", "Lone.rar", "Game1.iso");
        }

        [Test]
        public void should_not_offer_the_later_volumes_of_a_multi_volume_archive_as_extras()
        {
            var path = @"C:\Test\";
            var names = new[]
            {
                "Game.part01.rar", "Game.part02.rar",
                "Old.rar", "Old.r00", "Old.s00",
                "Span.zip", "Span.z01",
                "Game.sfv", "Game.nfo"
            };

            GivenFiles(names.Select(n => Path.Combine(path, n)));

            Subject.GetNonVideoFiles(path).Select(Path.GetFileName).Should().BeEquivalentTo("Game.sfv", "Game.nfo");
        }

        [Test]
        public void should_keep_a_lone_numbered_file_that_is_no_volume_of_anything()
        {
            // Game.bin.001 is a split disc image, an ordinary game file.
            var path = @"C:\Test\";

            GivenFiles(new[] { Path.Combine(path, "Game.bin.001"), Path.Combine(path, "Game.bin.002") });

            Subject.GetVideoFiles(path).Should().HaveCount(2);
        }

        [TestCase("Extras")]
        [TestCase("@eadir")]
        [TestCase("extrafanart")]
        [TestCase("Plex Versions")]
        [TestCase(".secret")]
        [TestCase(".hidden")]
        [TestCase(".unwanted")]
        public void should_filter_certain_sub_folders(string subFolder)
        {
            var path = @"C:\Test\";
            var files = GetFiles(path).ToList();
            var specialFiles = GetFiles(path, subFolder).ToList();
            var allFiles = files.Concat(specialFiles);

            var filteredFiles = Subject.FilterPaths(path, allFiles);
            filteredFiles.Should().NotContain(specialFiles);
            filteredFiles.Count.Should().BeGreaterThan(0);
        }

        [Test]
        public void should_skip_a_file_whose_name_cannot_be_opened_and_warn_about_it_once()
        {
            var path = @"C:\Test\".AsOsAgnostic();

            GivenFiles(new[] { path + "Pok\uFFFDmon.xci", path + "Pok\uFFFDmon.nfo", path + "Game.xci", path + "Game.nfo" });

            Subject.GetVideoFiles(path).Select(Path.GetFileName).Should().BeEquivalentTo("Game.xci");
            Subject.GetNonVideoFiles(path).Select(Path.GetFileName).Should().BeEquivalentTo("Game.nfo");
            Subject.GetVideoFiles(path).Should().HaveCount(1);

            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_keep_a_file_that_really_has_a_replacement_character_in_its_name()
        {
            var path = @"C:\Test\".AsOsAgnostic();
            var file = path + "Pok\uFFFDmon.xci";

            GivenFiles(new[] { file });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(file))
                  .Returns(true);

            Subject.GetVideoFiles(path).Should().Equal(file);
        }

        [Test]
        public void should_not_look_up_ordinary_file_names()
        {
            var path = @"C:\Test\".AsOsAgnostic();

            GivenFiles(GetFiles(path));

            Subject.GetVideoFiles(path).Should().NotBeEmpty();

            Mocker.GetMock<IDiskProvider>().Verify(s => s.FileExists(It.IsAny<string>()), Times.Never());
        }
    }
}
