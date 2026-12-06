using System;
using System.IO;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Test.Common;

namespace NzbDrone.Common.Test.DiskTests
{
    public abstract class DiskProviderFixtureBase<TSubject> : TestBase<TSubject>
        where TSubject : class, IDiskProvider
    {
        [Test]
        public void writealltext_should_truncate_existing()
        {
            var file = GetTempFilePath();

            Subject.WriteAllText(file, "A pretty long string");
            Subject.WriteAllText(file, "A short string");
            Subject.ReadAllText(file).Should().Be("A short string");
        }

        [Test]
        public void file_exists_should_find_a_file_reached_by_a_non_canonical_path()
        {
            var folder = GetTempFilePath();
            Directory.CreateDirectory(folder);

            var file = Path.Combine(folder, "game.nup");
            Subject.WriteAllText(file, "twelve bytes");

            var sep = Path.DirectorySeparatorChar;
            var doubled = folder + sep + sep + "game.nup";
            var dotted = folder + sep + "." + sep + "game.nup";

            Subject.FileExists(doubled).Should().BeTrue();
            Subject.FileExists(dotted).Should().BeTrue();
            Subject.GetFileSize(doubled).Should().Be(12);
        }

        [Test]
        public void file_exists_should_still_reject_wrong_casing_on_a_case_sensitive_comparison()
        {
            if (OsInfo.IsOsx)
            {
                // The actual casing is only looked up on Windows, and macOS volumes ignore case.
                Assert.Ignore("Wrong casing is not detected on macOS.");
            }

            var file = GetTempFilePath();
            Subject.WriteAllText(file, "data");

            var wrongCase = Path.Combine(Path.GetDirectoryName(file), Path.GetFileName(file).ToUpperInvariant());

            if (wrongCase == file)
            {
                Assert.Ignore("Temp file name has no letters to change the casing of.");
            }

            Subject.FileExists(wrongCase, StringComparison.Ordinal).Should().BeFalse();
        }

        [Test]
        public void directory_exist_should_be_able_to_find_existing_folder()
        {
            Subject.FolderExists(TempFolder).Should().BeTrue();
        }

        [Test]
        public void directory_exist_should_be_able_to_find_existing_unc_share()
        {
            WindowsOnly();

            Subject.FolderExists(@"\\localhost\c$").Should().BeTrue();
        }

        [Test]
        public void directory_exist_should_not_be_able_to_find_none_existing_folder()
        {
            Subject.FolderExists(@"C:\ThisBetterNotExist\".AsOsAgnostic()).Should().BeFalse();
        }

        protected abstract void SetWritePermissions(string path, bool writable);

        [Test]
        public void FolderWritable_should_return_true_for_writable_directory()
        {
            var tempFolder = GetTempFilePath();
            Directory.CreateDirectory(tempFolder);

            var result = Subject.FolderWritable(tempFolder);

            result.Should().BeTrue();
        }

        [Test]
        public void FolderWritable_should_return_false_for_unwritable_directory()
        {
            var tempFolder = GetTempFilePath();
            Directory.CreateDirectory(tempFolder);

            SetWritePermissions(tempFolder, false);
            try
            {
                var result = Subject.FolderWritable(tempFolder);

                result.Should().BeFalse();
            }
            finally
            {
                SetWritePermissions(tempFolder, true);
            }
        }

        [Test]
        public void MoveFile_should_overwrite_existing_file()
        {
            var source1 = GetTempFilePath();
            var source2 = GetTempFilePath();
            var destination = GetTempFilePath();

            File.WriteAllText(source1, "SourceFile1");
            File.WriteAllText(source2, "SourceFile2");

            Subject.MoveFile(source1, destination);
            Subject.MoveFile(source2, destination, true);

            File.Exists(destination).Should().BeTrue();
        }

        [Test]
        public void MoveFile_should_not_move_overwrite_itself()
        {
            var source = GetTempFilePath();

            File.WriteAllText(source, "SourceFile1");

            Assert.Throws<IOException>(() => Subject.MoveFile(source, source, true));

            File.Exists(source).Should().BeTrue();
        }

        [Test]
        public void IsSameFile_should_be_true_for_the_same_file()
        {
            var file = GetTempFilePath();
            File.WriteAllText(file, "Content");

            Subject.IsSameFile(file, file).Should().BeTrue();
        }

        [Test]
        public void IsSameFile_should_be_false_for_distinct_files_with_equal_content()
        {
            var first = GetTempFilePath();
            var second = GetTempFilePath();
            File.WriteAllText(first, "Content");
            File.WriteAllText(second, "Content");

            Subject.IsSameFile(first, second).Should().BeFalse();
        }

        [Test]
        public void IsSameFile_should_be_false_when_either_path_is_missing()
        {
            var file = GetTempFilePath();
            File.WriteAllText(file, "Content");

            Subject.IsSameFile(file, GetTempFilePath()).Should().BeFalse();
            Subject.IsSameFile(GetTempFilePath(), file).Should().BeFalse();
        }

        [Test]
        public void IsSameFile_should_be_true_for_a_hard_link()
        {
            var file = GetTempFilePath();
            var link = GetTempFilePath();
            File.WriteAllText(file, "Content");

            Subject.TryCreateHardLink(file, link).Should().BeTrue();

            Subject.IsSameFile(file, link).Should().BeTrue();
        }

        [Test]
        public void IsSameFile_should_identify_folders_reached_through_a_symlinked_parent()
        {
            PosixOnly();

            var root = GetTempFilePath();
            var realGames = Path.Combine(root, "real");
            var game = Path.Combine(realGames, "Game (2022)");
            var aliasGames = Path.Combine(root, "alias");
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(game, "game.iso"), "Content");
            Directory.CreateSymbolicLink(aliasGames, realGames);

            var aliasGame = Path.Combine(aliasGames, "Game (2022)");

            Subject.IsSameFile(game, aliasGame).Should().BeTrue();
            Subject.IsSameFile(Path.Combine(game, "game.iso"), Path.Combine(aliasGame, "game.iso")).Should().BeTrue();
            Subject.IsSameFile(game, realGames).Should().BeFalse();
        }

        [Test]
        public void IsSameFile_should_identify_a_file_through_its_unc_share_path()
        {
            WindowsOnly();

            // The reported data loss: \\host\share\... and the drive behind it.
            var file = GetTempFilePath();
            File.WriteAllText(file, "Content");

            var root = Path.GetPathRoot(file);
            var unc = $@"\\localhost\{root[0]}$\{file.Substring(root.Length)}";

            Subject.IsSameFile(file, unc).Should().BeTrue();
            Subject.IsSameFile(Path.GetDirectoryName(file), Path.GetDirectoryName(unc)).Should().BeTrue();
        }

        [Test]
        public void MoveFile_should_not_delete_source_when_overwriting_an_alias_of_it()
        {
            var file = GetTempFilePath();
            var link = GetTempFilePath();
            File.WriteAllText(file, "Content");
            Subject.TryCreateHardLink(file, link).Should().BeTrue();

            Assert.Throws<SameFileOnDiskException>(() => Subject.MoveFile(link, file, true));

            File.ReadAllText(file).Should().Be("Content");
        }

        [Test]
        public void should_be_able_to_move_read_only_file()
        {
            var source = GetTempFilePath();
            var destination = GetTempFilePath();

            Subject.WriteAllText(source, "SourceFile");
            Subject.WriteAllText(destination, "DestinationFile");

            File.SetAttributes(source, FileAttributes.ReadOnly);
            File.SetAttributes(destination, FileAttributes.ReadOnly);

            Subject.MoveFile(source, destination, true);
        }

        [Test]
        public void should_be_able_to_delete_directory_with_read_only_file()
        {
            var sourceDir = GetTempFilePath();
            var source = Path.Combine(sourceDir, "test.txt");

            Directory.CreateDirectory(sourceDir);

            Subject.WriteAllText(source, "SourceFile");

            File.SetAttributes(source, FileAttributes.ReadOnly);

            Subject.DeleteFolder(sourceDir, true);

            Directory.Exists(sourceDir).Should().BeFalse();
        }

        [Test]
        public void empty_folder_should_return_folder_modified_date()
        {
            var tempfolder = new DirectoryInfo(TempFolder);
            Subject.FolderGetLastWrite(TempFolder).Should().Be(tempfolder.LastWriteTimeUtc);
        }

        [Test]
        public void folder_should_return_correct_value_for_last_write()
        {
            var testDir = GetTempFilePath();
            var testFile = Path.Combine(testDir, Path.GetRandomFileName());

            Directory.CreateDirectory(testDir);

            Subject.FolderSetLastWriteTime(TempFolder, DateTime.UtcNow.AddMinutes(-5));

            TestLogger.Info("Path is: {0}", testFile);

            Subject.WriteAllText(testFile, "Test");

            Subject.FolderGetLastWrite(TempFolder).Should().BeOnOrAfter(DateTime.UtcNow.AddMinutes(-1));
            Subject.FolderGetLastWrite(TempFolder).Should().BeBefore(DateTime.UtcNow.AddMinutes(1));
        }

        [Test]
        public void should_return_false_for_unlocked_file()
        {
            var testFile = GetTempFilePath();
            Subject.WriteAllText(testFile, default(Guid).ToString());

            Subject.IsFileLocked(testFile).Should().BeFalse();
        }

        [Test]
        public void should_return_false_for_unlocked_and_readonly_file()
        {
            var testFile = GetTempFilePath();
            Subject.WriteAllText(testFile, default(Guid).ToString());

            File.SetAttributes(testFile, FileAttributes.ReadOnly);

            Subject.IsFileLocked(testFile).Should().BeFalse();
        }

        [Test]
        public void should_return_true_for_unlocked_file()
        {
            var testFile = GetTempFilePath();
            Subject.WriteAllText(testFile, default(Guid).ToString());

            using (var file = File.OpenWrite(testFile))
            {
                Subject.IsFileLocked(testFile).Should().BeTrue();
            }
        }

        [Test]
        public void should_be_able_to_set_permission_from_parrent()
        {
            var testFile = GetTempFilePath();
            Subject.WriteAllText(testFile, default(Guid).ToString());

            Subject.InheritFolderPermissions(testFile);
        }

        [Test]
        public void should_be_set_last_file_write()
        {
            var testFile = GetTempFilePath();
            Subject.WriteAllText(testFile, default(Guid).ToString());

            var lastWriteTime = DateTime.SpecifyKind(new DateTime(2012, 1, 2), DateTimeKind.Utc);

            Subject.FileSetLastWriteTime(testFile, lastWriteTime);
            Subject.FileGetLastWrite(testFile).Should().Be(lastWriteTime);
        }

        [Test]
        public void GetParentFolder_should_remove_trailing_slash_before_getting_parent_folder()
        {
            var path = @"C:\Test\TV\".AsOsAgnostic();
            var parent = @"C:\Test".AsOsAgnostic();

            Subject.GetParentFolder(path).Should().Be(parent);
        }

        [Test]
        public void RemoveEmptySubfolders_should_remove_nested_empty_folder()
        {
            var mainDir = GetTempFilePath();
            var subDir1 = Path.Combine(mainDir, "depth1");
            var subDir2 = Path.Combine(subDir1, "depth2");
            Directory.CreateDirectory(subDir2);

            Subject.RemoveEmptySubfolders(mainDir);

            Directory.Exists(mainDir).Should().Be(true);
            Directory.Exists(subDir1).Should().Be(false);
        }

        [Test]
        public void RemoveEmptySubfolders_should_not_remove_nested_nonempty_folder()
        {
            var mainDir = GetTempFilePath();
            var subDir1 = Path.Combine(mainDir, "depth1");
            var subDir2 = Path.Combine(subDir1, "depth2");
            var file = Path.Combine(subDir1, "file1.txt");
            Directory.CreateDirectory(subDir2);
            File.WriteAllText(file, "I should not be deleted");

            Subject.RemoveEmptySubfolders(mainDir);

            Directory.Exists(mainDir).Should().Be(true);
            Directory.Exists(subDir1).Should().Be(true);
            Directory.Exists(subDir2).Should().Be(false);
            File.Exists(file).Should().Be(true);
        }

        private void DoHardLinkRename(FileShare fileShare)
        {
            var sourceDir = GetTempFilePath();
            var source = Path.Combine(sourceDir, "test.txt");
            var destination = Path.Combine(sourceDir, "destination.txt");
            var rename = Path.Combine(sourceDir, "rename.txt");

            Directory.CreateDirectory(sourceDir);

            File.WriteAllText(source, "SourceFile");

            Subject.TryCreateHardLink(source, destination).Should().BeTrue();

            using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read, fileShare))
            {
                stream.ReadByte();

                Subject.MoveFile(destination, rename);

                stream.ReadByte();
            }

            File.Exists(rename).Should().BeTrue();
            File.Exists(destination).Should().BeFalse();

            File.AppendAllText(source, "Test");
            File.ReadAllText(rename).Should().Be("SourceFileTest");
        }

        [Test]
        public void should_be_able_to_rename_open_hardlinks_with_fileshare_delete()
        {
            DoHardLinkRename(FileShare.Delete);
        }

        [Test]
        [Ignore("No longer behaving this way in a Windows 10 Feature Update")]
        public void should_not_be_able_to_rename_open_hardlinks_with_fileshare_none()
        {
            Assert.Throws<IOException>(() => DoHardLinkRename(FileShare.None));
        }

        [Test]
        [Ignore("No longer behaving this way in a Windows 10 Feature Update")]
        public void should_not_be_able_to_rename_open_hardlinks_with_fileshare_write()
        {
            Assert.Throws<IOException>(() => DoHardLinkRename(FileShare.Read));
        }
    }
}
