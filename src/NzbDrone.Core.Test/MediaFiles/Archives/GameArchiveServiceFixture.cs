using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archives;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;
using DictionarySizeLimits = SharpCompress.Common.DictionarySizeLimits;

namespace NzbDrone.Core.Test.MediaFiles.Archives
{
    [TestFixture]
    public class GameArchiveServiceFixture : CoreTest<GameArchiveService>
    {
        // Committed asset, built with the 7-Zip CLI (not SharpCompress, which
        // would be testing the library against itself): a 1024-byte dummy .xci
        // alongside the junk a BlueRoms release ships, in a 288-byte archive.
        private const string EntryName = "Kirby Test Game [0100ABC].xci";
        private const long EntrySize = 1024;

        // A PC-shaped payload: an exe, data files and a subfolder, and not one
        // console ROM extension anywhere — the shape that could never satisfy the
        // exactly-one-ROM rule, so every re-grab of it failed identically.
        private const string PcArchive = "Files/TestPcGameArchive.7z";
        private const long PcArchiveTotalSize = 1856;
        private const int PcArchiveFileCount = 4;

        // The PC payload of the 7z above and a few more files, with an empty file
        // (data/empty.dat) among them, which a 7z stores without a data stream.
        // Both made with the 7-Zip CLI (7z a, LZMA2, solid); the second with
        // -pSecret123 and the headers left in the clear, which encrypts the data
        // of every file with content and leaves the empty one as it is.
        private const string EmptyFileArchive = "Files/TestPcGameArchiveEmptyFile.7z";
        private const string EmptyFilePasswordArchive = "Files/TestPcGameArchiveEmptyFilePassword.7z";
        private const long EmptyFileArchiveTotalSize = 2048 + 6000 + 600 + 17;
        private const string EmptyFileArchiveExeSha256 = "bac7daf8a68f19ec89906cfdef3f300df49041eee0c68261a18362ddae47ef67";
        private const string EmptyFileArchiveResourceSha256 = "ebac2a7566083b5d8a99dd9921d97ad87f1e9e48fc139b3270472edadebd2bfa";

        // Game.exe (1024 bytes) and data.bin (40000 bytes), random, in a solid 7z
        // with a plain header (7z a -mhc=off -mmt=1) and a 16 KiB dictionary:
        // -m0=lzma:d=16k and -m0=lzma2:d=16k. They are far below the real limits;
        // the tests lower the limit under their dictionary.
        private const string LzmaDictionaryArchive = "Files/TestLimitLzmaArchive.7z";
        private const string Lzma2DictionaryArchive = "Files/TestLimitLzma2Archive.7z";
        private const string DictionaryArchiveDataSha256 = "2bd34b46e2d2c3aab390ed8ce59970d29231a38f51db2410c49f5fe2e41d01df";
        private const string DictionaryArchiveExeSha256 = "aee11b3655011ced9dce07ead16568deed522e312c7dd04b024376d667c91480";

        // One lone .msi, nothing else — the shape of the 2026-10-26 incident
        // (a trojan .msi archived under a bare game title with no release
        // group token anywhere to catch it on).
        private const string InstallerOnlyArchive = "Files/TestInstallerOnlyArchive.zip";

        // The multi-volume sets are the committed files in Files/Volumes (see the
        // README there for how each was made). The 7z and zip sets are built with
        // the real 7-Zip and Info-ZIP tools; the RAR sets are the SharpCompress
        // project's own test archives, since there is no RAR compressor to build
        // them with. Their payload hashes were checked against an independent
        // extractor (unar).
        private const string RarExeSha256 = "8557928804f57ecc340b3bb38b095a3607474ec8deb0076f316fcfe02b562106";
        private const string RarJpgSha256 = "b251c7501fb0f55dd4a92feabe0a6f5733bc40a02679498155fae9b30138fc53";
        private const string RarTxtSha256 = "4d581d93d369f6e1c9b295ff38d82dabd577f927dfaf0c35818c015c85e322d9";
        private const long RarPayloadSize = 45056 + 40372 + 15498;
        private const string SevenZipResourceSha256 = "ef1e092fbbac44cd238ac9d7b9e9c098e1ffcb1c3a4bedb3dcf529663d5147d5";
        private const string SplitZipResourceSha256 = "dc6e8b0d84237ac4bcef0b57b0776b1b5fe190a64c5d3c90be66dd651f100630";
        private const long SevenZipPayloadSize = 26714;
        private const long SplitZipPayloadSize = 92714;
        private const int LingoFileCount = 4;

        // Rar3.stored.* and Rar3.storedrom.* are written by MakeStoredRar.py (see
        // the README there). Their ISO and ROM record no size; 7-Zip extracts
        // them and checks every CRC.
        private const string StoredReadmeSha256 = "873d73503f279df8dac71e8ad28b1ee7e2d562fd230297589955e8c79465a465";
        private const string StoredIsoSha256 = "5882f689b055023a575485b9e070ce15deb02b4bce426fa5e5e153a4a300deea";
        private const string StoredRomSha256 = "2564066886b23876853e02287a64f3b6437437d40ade11faac8e7b72c0757a2a";
        private const long StoredReadmeSize = 65;
        private const long StoredIsoSize = 25000;
        private const long StoredRomSize = 3000;

        private static readonly string[] Ps5Dump =
        {
            "PPSA01234-app0/eboot.bin",
            "PPSA01234-app0/sce_sys/param.json",
            "PPSA01234-app0/data/notes.md",
            "duplex.nfo"
        };

        private string _archivePath;
        private GameArchiveExtractor _extractor;

        [SetUp]
        public void Setup()
        {
            _archivePath = GetTestPath("Files/TestGameArchive.7z");

            // Real disk behaviour, driven synchronously through the mock: the
            // archive reads and the extraction both have to touch real bytes.
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns<string>(Directory.Exists);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(It.IsAny<string>()))
                  .Returns<string>(File.Exists);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                  .Returns<string, bool>((path, recursive) =>
                      Directory.GetFiles(path, "*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.OpenWriteStream(It.IsAny<string>()))
                  .Returns<string>(File.Create);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.DeleteFile(It.IsAny<string>()))
                  .Callback<string>(File.Delete);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                  .Callback<string, string, bool>((source, destination, overwrite) => File.Move(source, destination, overwrite));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.CreateFolder(It.IsAny<string>()))
                  .Callback<string>(path => Directory.CreateDirectory(path));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.DeleteFolder(It.IsAny<string>(), It.IsAny<bool>()))
                  .Callback<string, bool>((path, recursive) => Directory.Delete(path, recursive));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(It.IsAny<string>()))
                  .Returns<string>(Directory.GetDirectories);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.MoveFolder(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                  .Callback<string, string, bool>((source, destination, overwrite) => Directory.Move(source, destination));

            _extractor = Mocker.Resolve<GameArchiveExtractor>();
        }

        private string GivenReleaseFolder(bool withLooseGameFile = false)
        {
            // The exact shape of the release that caused this: one .7z beside a
            // filler .pad directory, a scene html file, metadata and artwork.
            var folder = Path.Combine(TempFolder, "Kirby Return to Dream Land Deluxe (BlueRoms)");

            Directory.CreateDirectory(Path.Combine(folder, ".pad"));
            Directory.CreateDirectory(Path.Combine(folder, "imgs"));

            File.Copy(_archivePath, Path.Combine(folder, "Kirby Return to Dream Land Deluxe.7z"));
            File.WriteAllText(Path.Combine(folder, ".pad", "0"), "filler");
            File.WriteAllText(Path.Combine(folder, "BLUEROMS.WS.html"), "<html></html>");
            File.WriteAllText(Path.Combine(folder, "metadata.json"), "{}");
            File.WriteAllText(Path.Combine(folder, "imgs", "cover.jpg"), "jpg");

            if (withLooseGameFile)
            {
                File.WriteAllText(Path.Combine(folder, "Kirby.nsp"), "nsp");
            }

            return folder;
        }

        private static bool WholeArchiveAllowedFor(PlatformFamily platform)
        {
            return ImportDecisionMaker.AllowsWholeArchiveExtraction(new Game { Platform = platform });
        }

        // Each entry holds its own name.
        private string GivenZip(string name, params string[] entries)
        {
            var path = Path.Combine(TempFolder, name);

            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (var entry in entries)
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(entry).Open()))
                    {
                        writer.Write(entry);
                    }
                }
            }

            return path;
        }

        // A zip cut into two raw pieces, in a release folder of its own. The cut
        // is inside the entries' local records, so the second piece cannot be
        // mistaken for a volume with headers of its own.
        private string GivenSplitZipRelease(params string[] entries)
        {
            var folder = Path.Combine(TempFolder, "Ghost.of.Yotei.Complete.Edition.incl.DLC.PS5-DUPLEX");
            var bytes = File.ReadAllBytes(GivenZip("whole.zip", entries));
            const int cut = 70;

            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "game.zip.001"), bytes.Take(cut).ToArray());
            File.WriteAllBytes(Path.Combine(folder, "game.zip.002"), bytes.Skip(cut).ToArray());
            File.WriteAllText(Path.Combine(folder, "game.nfo"), "nfo");

            return folder;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void should_extract_a_ps5_dump_whole_from_a_volume_set(bool handedTheFolder)
        {
            // notes.md carries a Mega Drive ROM extension; it is not the game.
            var folder = GivenSplitZipRelease(Ps5Dump);
            var path = handedTheFolder ? folder : Path.Combine(folder, "game.zip.001");
            var destination = Path.Combine(TempFolder, "Ghost of Yotei");

            var inspection = Subject.InspectImportUnit(path, WholeArchiveAllowedFor(PlatformFamily.SonyPS5));

            inspection.ExtractWholeArchive.Should().BeTrue();
            inspection.EntryNames.Should().BeEquivalentTo(Ps5Dump);
            inspection.EntrySize.Should().Be(Ps5Dump.Sum(e => e.Length));

            _extractor.ExtractArchive(inspection, destination);

            foreach (var entry in Ps5Dump)
            {
                File.ReadAllText(Path.Combine(destination, entry)).Should().Be(entry);
            }
        }

        [Test]
        public void should_extract_a_ps4_package_archive_whole()
        {
            var archive = GivenZip("game.zip", "UP0000-CUSA00001_00-GAME.pkg", "game.nfo");

            var inspection = Subject.InspectImportUnit(archive, WholeArchiveAllowedFor(PlatformFamily.SonyPS4));

            inspection.ExtractWholeArchive.Should().BeTrue();
            inspection.EntryNames.Should().Contain("UP0000-CUSA00001_00-GAME.pkg");
        }

        [Test]
        public void should_refuse_a_volume_set_with_no_rom_for_a_switch_game()
        {
            var folder = GivenSplitZipRelease("title/eboot.bin", "title/data.dat");

            var ex = Assert.Throws<GameArchiveExtractionException>(
                () => Subject.InspectImportUnit(folder, WholeArchiveAllowedFor(PlatformFamily.NintendoSwitch)));

            ex.Message.Should().Contain("holds no game file that can be extracted for this platform");
        }

        [Test]
        public void should_refuse_an_installer_only_archive_for_a_ps5_game()
        {
            Subject.InspectImportUnit(GetTestPath(InstallerOnlyArchive), WholeArchiveAllowedFor(PlatformFamily.SonyPS5)).Should().BeNull();
        }

        [Test]
        public void should_not_take_an_asset_archive_for_the_wrapper_of_a_dumped_game_folder()
        {
            // Extracting data.zip would import it in place of the game around it.
            var folder = Path.Combine(TempFolder, "Game.X360");

            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "default.xex"), "xex");
            File.Move(GivenZip("data.zip", "asset.txt"), Path.Combine(folder, "data.zip"));

            Subject.InspectImportUnit(folder, WholeArchiveAllowedFor(PlatformFamily.Xbox)).Should().BeNull();
        }

        [Test]
        public void should_report_the_single_game_file_inside_an_archive()
        {
            var inspection = Subject.InspectImportUnit(_archivePath);

            inspection.Should().NotBeNull();
            inspection.ArchivePath.Should().Be(_archivePath);
            inspection.EntryName.Should().Be(EntryName);
        }

        [Test]
        public void should_report_the_uncompressed_entry_size()
        {
            // The whole archive is 288 bytes on disk; budgeting free space or
            // comparing quality on that number is the bug being fixed.
            var inspection = Subject.InspectImportUnit(_archivePath);

            inspection.EntrySize.Should().Be(EntrySize);
            new FileInfo(_archivePath).Length.Should().BeLessThan(EntrySize);
        }

        [Test]
        public void should_find_the_archive_inside_a_folder_shaped_release()
        {
            // The regression that matters: a folder release never gets its files
            // enumerated by the import path, so the archive has to be found here.
            var folder = GivenReleaseFolder();

            var inspection = Subject.InspectImportUnit(folder);

            inspection.Should().NotBeNull();
            inspection.ArchivePath.Should().Be(Path.Combine(folder, "Kirby Return to Dream Land Deluxe.7z"));
            inspection.EntryName.Should().Be(EntryName);
            inspection.EntrySize.Should().Be(EntrySize);
        }

        private static LocalGame GivenImportOf(string path, PlatformFamily platform)
        {
            return new LocalGame { Path = path, Game = new Game { Platform = platform } };
        }

        [TestCase(PlatformFamily.NintendoSwitch)]
        [TestCase(PlatformFamily.SonyPS5)]
        [TestCase(PlatformFamily.Xbox)]
        public void should_call_a_console_release_folder_that_still_holds_its_archive_unplayable(PlatformFamily platform)
        {
            // The folder import copies everything it is given: a .7z in a console
            // game folder, replacing the working file the game had.
            var folder = GivenReleaseFolder(true);

            var reason = Subject.FindUnplayableImportReason(GivenImportOf(folder, platform));

            reason.Should().Contain("Kirby Return to Dream Land Deluxe.7z");
        }

        [TestCase(PlatformFamily.Unknown)]
        [TestCase(PlatformFamily.PC)]
        [TestCase(PlatformFamily.Linux)]
        [TestCase(PlatformFamily.Mac)]
        public void should_not_call_a_pc_release_folder_with_an_archive_unplayable(PlatformFamily platform)
        {
            var folder = GivenReleaseFolder();

            Subject.FindUnplayableImportReason(GivenImportOf(folder, platform)).Should().BeNull();
        }

        [Test]
        public void should_not_count_an_archive_in_a_hidden_folder_of_a_console_release()
        {
            var folder = Path.Combine(TempFolder, "Kirby (BlueRoms)");

            Directory.CreateDirectory(Path.Combine(folder, ".pad"));
            File.Copy(_archivePath, Path.Combine(folder, ".pad", "filler.7z"));
            File.WriteAllText(Path.Combine(folder, "Kirby.nsp"), "nsp");

            Subject.FindUnplayableImportReason(GivenImportOf(folder, PlatformFamily.NintendoSwitch)).Should().BeNull();
        }

        [Test]
        public void should_call_an_archive_file_that_was_not_inspected_unplayable()
        {
            Subject.FindUnplayableImportReason(GivenImportOf(_archivePath, PlatformFamily.NintendoSwitch)).Should().Contain("TestGameArchive.7z");
        }

        [Test]
        public void should_not_call_an_inspected_archive_unplayable()
        {
            var localGame = GivenImportOf(_archivePath, PlatformFamily.NintendoSwitch);
            localGame.ArchiveInspection = Subject.InspectImportUnit(_archivePath);

            Subject.FindUnplayableImportReason(localGame).Should().BeNull();
        }

        [Test]
        public void should_not_call_a_loose_game_file_unplayable()
        {
            var path = Path.Combine(TempFolder, "Kirby.nsp");
            File.WriteAllText(path, "nsp");

            Subject.FindUnplayableImportReason(GivenImportOf(path, PlatformFamily.NintendoSwitch)).Should().BeNull();
        }

        [Test]
        public void should_not_touch_a_folder_that_already_holds_a_game_file()
        {
            var folder = GivenReleaseFolder(true);

            Subject.InspectImportUnit(folder).Should().BeNull();
        }

        [Test]
        public void should_not_inspect_a_folder_with_several_archives()
        {
            var folder = GivenReleaseFolder();
            File.Copy(_archivePath, Path.Combine(folder, "Kirby Return to Dream Land Deluxe.part2.7z"));

            Subject.InspectImportUnit(folder).Should().BeNull();
        }

        [Test]
        public void should_not_inspect_an_archive_with_no_game_file_inside()
        {
            Subject.InspectImportUnit(GetTestPath("Files/TestArchive.zip")).Should().BeNull();
        }

        [Test]
        public void should_treat_a_lone_first_volume_as_the_whole_archive()
        {
            // A 7z that fits in one piece still arrives as name.7z.001 when the
            // uploader asked for volumes; there is nothing else to wait for.
            var path = Path.Combine(TempFolder, "Game.7z.001");
            File.Copy(_archivePath, path);

            var inspection = Subject.InspectImportUnit(path);

            inspection.Should().NotBeNull();
            inspection.ArchivePath.Should().Be(path);
            inspection.EntryName.Should().Be(EntryName);
        }

        [TestCase("Game.7z.002", "Game.7z.001")]
        [TestCase("Game.zip.002", "Game.zip.001")]
        [TestCase("Game.part2.rar", "Game.part1.rar")]
        [TestCase("Game.r00", "Game.rar")]
        [TestCase("Game.z01", "Game.zip")]
        public void should_say_which_first_volume_is_missing(string fileName, string missing)
        {
            var path = Path.Combine(TempFolder, fileName);
            File.Copy(_archivePath, path);

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(path));

            ex.Message.Should().Contain(missing);
            ex.Message.Should().Contain("incomplete");
        }

        [TestCase("Game.xci")]
        [TestCase("Game.iso")]
        [TestCase("Game.nsp")]
        [TestCase("Game.nup")]
        public void should_not_inspect_a_file_that_is_not_a_container(string fileName)
        {
            var path = Path.Combine(TempFolder, fileName);
            File.Copy(_archivePath, path);

            Subject.InspectImportUnit(path).Should().BeNull();
        }

        [TestCase(".nsp")]
        [TestCase(".nsz")]
        [TestCase(".xci")]
        [TestCase(".nup")]
        public void should_treat_switch_family_containers_as_extractable_entries(string extension)
        {
            GameArchiveFiles.ExtractableEntryExtensions.Should().Contain(extension);
        }

        [Test]
        public void should_say_which_loose_archive_cannot_be_read()
        {
            var path = Path.Combine(TempFolder, "Corrupt.7z");
            File.WriteAllText(path, "this is not a 7z file");

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(path));

            ex.Message.Should().Contain("Corrupt.7z");
        }

        [Test]
        public void should_leave_a_folder_whose_only_archive_cannot_be_read_to_the_folder_transfer()
        {
            // As it always was: such an archive may be an asset of an installed
            // game, and the folder still imports as it is.
            var folder = Path.Combine(TempFolder, "Some Game (BlueRoms)");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "assets.zip"), "this is not a zip file");

            Subject.InspectImportUnit(folder).Should().BeNull();
        }

        [Test]
        public void should_extract_the_entry_and_leave_no_partial_file()
        {
            var inspection = Subject.InspectImportUnit(_archivePath);
            var destination = Path.Combine(TempFolder, "Kirby Test Game [Base].xci");

            _extractor.ExtractEntry(inspection, destination);

            File.Exists(destination).Should().BeTrue();
            new FileInfo(destination).Length.Should().Be(EntrySize);
            File.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_not_leave_a_partial_file_behind_when_extraction_fails()
        {
            // Otherwise the next disk scan adopts a truncated multi-gigabyte
            // write as the game file.
            var inspection = Subject.InspectImportUnit(_archivePath);
            inspection.EntryName = "NotInTheArchive.xci";

            var destination = Path.Combine(TempFolder, "Kirby Test Game [Base].xci");

            Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractEntry(inspection, destination));

            File.Exists(destination).Should().BeFalse();
            File.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_replace_a_stale_partial_file()
        {
            var inspection = Subject.InspectImportUnit(_archivePath);
            var destination = Path.Combine(TempFolder, "Kirby Test Game [Base].xci");

            File.WriteAllText(destination + ".partial~", "leftovers from a failed run");

            _extractor.ExtractEntry(inspection, destination);

            new FileInfo(destination).Length.Should().Be(EntrySize);
        }

        [Test]
        public void should_report_a_whole_archive_inspection_for_a_pc_payload()
        {
            var inspection = Subject.InspectImportUnit(GetTestPath(PcArchive), true);

            inspection.Should().NotBeNull();
            inspection.ExtractWholeArchive.Should().BeTrue();
            inspection.EntryName.Should().BeNull();
        }

        [Test]
        public void should_sum_the_uncompressed_entry_sizes_in_whole_archive_mode()
        {
            // FreeSpaceSpecification budgets on this; the 259-byte archive would
            // understate the tree that actually gets written.
            var inspection = Subject.InspectImportUnit(GetTestPath(PcArchive), true);

            inspection.EntrySize.Should().Be(PcArchiveTotalSize);
            new FileInfo(GetTestPath(PcArchive)).Length.Should().BeLessThan(PcArchiveTotalSize);
        }

        [Test]
        public void should_not_report_a_whole_archive_inspection_unless_the_caller_allows_it()
        {
            // A console release keeps the original reject-unless-one-ROM rule;
            // the platform gate that decides this lives in ImportDecisionMaker.
            Subject.InspectImportUnit(GetTestPath(PcArchive)).Should().BeNull();
        }

        [Test]
        public void should_still_prefer_the_single_rom_entry_when_whole_archive_is_allowed()
        {
            var inspection = Subject.InspectImportUnit(_archivePath, true);

            inspection.ExtractWholeArchive.Should().BeFalse();
            inspection.EntryName.Should().Be(EntryName);
            inspection.EntrySize.Should().Be(EntrySize);
        }

        [Test]
        public void should_refuse_an_archive_with_several_rom_entries_in_either_mode()
        {
            // Picking one would be a guess and merging them is not a folder
            // import, so whole-archive mode deliberately does not cover this.
            var path = GetTestPath("Files/TestMultiRomGameArchive.7z");

            Subject.InspectImportUnit(path).Should().BeNull();
            Subject.InspectImportUnit(path, true).Should().BeNull();
        }

        [Test]
        public void should_find_a_pc_archive_inside_a_folder_shaped_release()
        {
            var folder = Path.Combine(TempFolder, "Lingo 2 (2025) [FitGirl Repack]");
            Directory.CreateDirectory(folder);
            File.Copy(GetTestPath(PcArchive), Path.Combine(folder, "Lingo.2.rar"));

            var inspection = Subject.InspectImportUnit(folder, true);

            inspection.Should().NotBeNull();
            inspection.ExtractWholeArchive.Should().BeTrue();
        }

        [Test]
        public void should_extract_the_whole_archive_into_an_existing_game_folder()
        {
            var inspection = Subject.InspectImportUnit(GetTestPath(PcArchive), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            // The mover has already created the game folder by this point.
            Directory.CreateDirectory(destination);

            _extractor.ExtractArchive(inspection, destination);

            File.Exists(Path.Combine(destination, "Lingo.exe")).Should().BeTrue();
            File.Exists(Path.Combine(destination, "readme.txt")).Should().BeTrue();
            File.Exists(Path.Combine(destination, "data", "resource.dat")).Should().BeTrue();
            File.Exists(Path.Combine(destination, "data", "sub", "strings.bin")).Should().BeTrue();

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(PcArchiveFileCount);
        }

        [Test]
        public void should_not_inspect_an_archive_whose_extension_is_ignored()
        {
            Mocker.GetMock<IIgnoredExtensionService>()
                  .Setup(s => s.IsIgnored(It.IsAny<string>()))
                  .Returns<string>(p => Path.GetExtension(p) == ".7z");

            Subject.InspectImportUnit(_archivePath).Should().BeNull();
        }

        [Test]
        public void should_leave_ignored_entries_out_of_a_whole_archive_extraction()
        {
            var inspection = Subject.InspectImportUnit(GetTestPath(PcArchive), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            Mocker.GetMock<IIgnoredExtensionService>()
                  .Setup(s => s.IsIgnored(It.IsAny<string>()))
                  .Returns<string>(p => Path.GetExtension(p) == ".txt");

            _extractor.ExtractArchive(inspection, destination);

            File.Exists(Path.Combine(destination, "Lingo.exe")).Should().BeTrue();
            File.Exists(Path.Combine(destination, "readme.txt")).Should().BeFalse();
            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(PcArchiveFileCount - 1);
        }

        [Test]
        public void should_extract_the_whole_archive_when_the_game_folder_does_not_exist_yet()
        {
            var inspection = Subject.InspectImportUnit(GetTestPath(PcArchive), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            _extractor.ExtractArchive(inspection, destination);

            File.Exists(Path.Combine(destination, "Lingo.exe")).Should().BeTrue();
        }

        [Test]
        public void should_remove_the_partial_folder_after_a_whole_archive_extract()
        {
            // Otherwise the next DiskScanService.Scan adopts a half-written tree.
            var inspection = Subject.InspectImportUnit(GetTestPath(PcArchive), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            _extractor.ExtractArchive(inspection, destination);

            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_not_leave_a_partial_folder_behind_when_a_whole_archive_extract_fails()
        {
            var archivePath = Path.Combine(TempFolder, "GoneMissing.7z");
            File.Copy(GetTestPath(PcArchive), archivePath);

            var inspection = Subject.InspectImportUnit(archivePath, true);
            File.Delete(archivePath);

            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(inspection, destination));

            Directory.Exists(destination + ".partial~").Should().BeFalse();
            Directory.Exists(destination).Should().BeFalse();
        }

        [Test]
        public void should_replace_a_stale_partial_folder()
        {
            var inspection = Subject.InspectImportUnit(GetTestPath(PcArchive), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            Directory.CreateDirectory(destination + ".partial~");
            File.WriteAllText(Path.Combine(destination + ".partial~", "leftover.dat"), "from a failed run");

            _extractor.ExtractArchive(inspection, destination);

            File.Exists(Path.Combine(destination, "leftover.dat")).Should().BeFalse();
            File.Exists(Path.Combine(destination, "Lingo.exe")).Should().BeTrue();
        }

        [Test]
        public void should_refuse_whole_archive_extraction_when_entries_are_installer_only()
        {
            // Whole-archive extraction copies the tree verbatim with no
            // further per-file checks, so an archive wrapping nothing but a
            // Windows installer must never take that path — it has to fall
            // through to the "not exactly one ROM entry" refusal instead.
            Subject.InspectImportUnit(GetTestPath(InstallerOnlyArchive), true).Should().BeNull();
        }

        [Test]
        public void should_skip_archive_entries_that_escape_the_destination()
        {
            // An entry key is attacker-controlled: "../", a leading "/" and a
            // drive letter all write outside the game folder if taken verbatim.
            var inspection = Subject.InspectImportUnit(GetTestPath("Files/TestTraversalGameArchive.zip"), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            _extractor.ExtractArchive(inspection, destination);

            File.Exists(Path.Combine(destination, "safe", "ok.dat")).Should().BeTrue();
            File.Exists(Path.Combine(destination, "Lingo.exe")).Should().BeTrue();

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(2);

            File.Exists(Path.Combine(TempFolder, "escaped.dat")).Should().BeFalse();
            File.Exists(Path.Combine(TempFolder, "escaped2.dat")).Should().BeFalse();
            File.Exists(Path.Combine(TempFolder, "absolute.dat")).Should().BeFalse();

            // One per skipped entry. Without this the fixture teardown fails the
            // test for logging warnings, even though skipping them is the point.
            ExceptionVerification.ExpectedWarns(3);
        }

        [Test]
        public void should_inspect_a_7z_that_holds_an_empty_file()
        {
            // A 7z stores an empty file with no data stream at all, and the
            // archive reader once took every such file for an encrypted one and
            // so every archive that held one for password protected.
            var inspection = Subject.InspectImportUnit(GetTestPath(EmptyFileArchive), true);

            inspection.Should().NotBeNull();
            inspection.ExtractWholeArchive.Should().BeTrue();
            inspection.EntrySize.Should().Be(EmptyFileArchiveTotalSize);
        }

        [Test]
        public void should_extract_a_7z_that_holds_an_empty_file_whole()
        {
            var inspection = Subject.InspectImportUnit(GetTestPath(EmptyFileArchive), true);
            var destination = Path.Combine(TempFolder, "Empty File Game");

            _extractor.ExtractArchive(inspection, destination);

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(5);

            var empty = Path.Combine(destination, "data", "empty.dat");

            File.Exists(empty).Should().BeTrue();
            new FileInfo(empty).Length.Should().Be(0);
            Sha256(Path.Combine(destination, "Game.exe")).Should().Be(EmptyFileArchiveExeSha256);
            Sha256(Path.Combine(destination, "data", "resource.dat")).Should().Be(EmptyFileArchiveResourceSha256);
            new FileInfo(Path.Combine(destination, "data", "sub", "strings.bin")).Length.Should().Be(600);
            new FileInfo(Path.Combine(destination, "readme.txt")).Length.Should().Be(17);
            inspection.ExtractedSize.Should().Be(EmptyFileArchiveTotalSize);
            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_still_say_a_7z_with_an_empty_file_is_password_protected_when_it_is()
        {
            // The empty file is the one entry that is not encrypted; the others
            // are, and say so.
            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(GetTestPath(EmptyFilePasswordArchive), true));

            ex.Message.Should().Contain("TestPcGameArchiveEmptyFilePassword.7z");
            ex.Message.Should().Contain("password");
        }

        [Test]
        public void should_set_the_dictionary_limits_of_the_archive_reader()
        {
            // Opening an archive is what sets them; the library's 64 MiB default
            // would refuse archives that were packed with a larger dictionary.
            Subject.InspectImportUnit(_archivePath).Should().NotBeNull();

            DictionarySizeLimits.Lzma.Should().Be(ArchiveReaderLimits.MaxDictionaryBytes);
            DictionarySizeLimits.Lzma2.Should().Be(ArchiveReaderLimits.MaxDictionaryBytes);
            DictionarySizeLimits.Ppmd.Should().Be(ArchiveReaderLimits.MaxDictionaryBytes);
            DictionarySizeLimits.Rar5.Should().Be(ArchiveReaderLimits.MaxDictionaryBytes);
            ArchiveReaderLimits.MaxDictionaryBytes.Should().BeGreaterThan(64L * 1024 * 1024);
        }

        [TestCase(LzmaDictionaryArchive)]
        [TestCase(Lzma2DictionaryArchive)]
        public void should_extract_an_archive_packed_with_a_dictionary_within_the_limits(string archive)
        {
            var inspection = Subject.InspectImportUnit(GetTestPath(archive), true);
            var destination = Path.Combine(TempFolder, "Dictionary Game");

            _extractor.ExtractArchive(inspection, destination);

            Sha256(Path.Combine(destination, "Game.exe")).Should().Be(DictionaryArchiveExeSha256);
            Sha256(Path.Combine(destination, "data.bin")).Should().Be(DictionaryArchiveDataSha256);
        }

        [Test]
        public void should_say_an_lzma_archive_needs_a_larger_dictionary_than_allowed()
        {
            ShouldRefuseForTheDictionaryLimit(LzmaDictionaryArchive, () => DictionarySizeLimits.Lzma = 8192);
        }

        [Test]
        public void should_say_an_lzma2_archive_needs_a_larger_dictionary_than_allowed()
        {
            // LZMA2 keeps only the history it has produced, so it reaches its limit
            // in the middle of the extraction and not when the stream is opened.
            ShouldRefuseForTheDictionaryLimit(Lzma2DictionaryArchive, () => DictionarySizeLimits.Lzma2 = 4096);
        }

        private void ShouldRefuseForTheDictionaryLimit(string archive, Action lowerTheLimit)
        {
            // The peek runs before the limit is lowered: its first open is what
            // sets the limits, and it reads only the headers.
            var inspection = Subject.InspectImportUnit(GetTestPath(archive), true);
            var destination = Path.Combine(TempFolder, "Dictionary Game");

            inspection.Should().NotBeNull();

            try
            {
                lowerTheLimit();

                var ex = Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(inspection, destination));

                ex.Message.Should().Contain(Path.GetFileName(archive));
                ex.Message.Should().Contain("larger compression dictionary");
                ex.Message.Should().Contain("by hand");
                ex.Message.Should().NotContain("damaged");
            }
            finally
            {
                ArchiveReaderLimits.Apply();
            }

            Directory.Exists(destination + ".partial~").Should().BeFalse();
            Directory.Exists(destination).Should().BeFalse();
        }

        private string GivenVolumeSet(string prefix, string folderName = "Release")
        {
            var folder = Path.Combine(TempFolder, folderName);

            Directory.CreateDirectory(folder);

            foreach (var file in Directory.GetFiles(GetTestPath("Files/Volumes"), prefix + "*"))
            {
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
            }

            return folder;
        }

        private GameArchiveInspection GivenWholeArchiveInspection(string folder)
        {
            // What the peek hands over for a set, built here from the real volume
            // finder so the extraction is tested on its own.
            var set = ArchiveVolumes.Find(Directory.GetFiles(folder)).Single();

            return new GameArchiveInspection
            {
                ArchivePath = set.FirstVolume,
                Volumes = set.Volumes,
                ExtractWholeArchive = true
            };
        }

        private static string Sha256(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            }
        }

        private static string FindExtracted(string destination, string fileName)
        {
            return Directory.GetFiles(destination, fileName, SearchOption.AllDirectories).Single();
        }

        [TestCase("Lingo.7z.001")]
        [TestCase("Lingo.7z.003")]
        public void should_inspect_a_split_7z_from_any_of_its_volumes(string handedVolume)
        {
            var folder = GivenVolumeSet("Lingo.7z.");

            var inspection = Subject.InspectImportUnit(Path.Combine(folder, handedVolume), true);

            inspection.Should().NotBeNull();
            inspection.ExtractWholeArchive.Should().BeTrue();
            inspection.ArchivePath.Should().Be(Path.Combine(folder, "Lingo.7z.001"));
            inspection.Volumes.Select(Path.GetFileName).Should().Equal("Lingo.7z.001", "Lingo.7z.002", "Lingo.7z.003", "Lingo.7z.004");
            inspection.EntrySize.Should().Be(SevenZipPayloadSize);
        }

        [Test]
        public void should_extract_a_split_7z_through_all_its_volumes()
        {
            var folder = GivenVolumeSet("Lingo.7z.");
            var inspection = Subject.InspectImportUnit(Path.Combine(folder, "Lingo.7z.001"), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            _extractor.ExtractArchive(inspection, destination);

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(LingoFileCount);
            new FileInfo(FindExtracted(destination, "Lingo.exe")).Length.Should().Be(2048);
            new FileInfo(FindExtracted(destination, "strings.bin")).Length.Should().Be(600);
            Sha256(FindExtracted(destination, "resource.dat")).Should().Be(SevenZipResourceSha256);

            // The download is never touched, and nothing half-written is left.
            Directory.GetFiles(folder).Should().HaveCount(4);
            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_extract_a_raw_split_zip()
        {
            var folder = GivenVolumeSet("LingoZip.zip.");
            var inspection = Subject.InspectImportUnit(Path.Combine(folder, "LingoZip.zip.001"), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            inspection.Should().NotBeNull();
            inspection.Volumes.Should().HaveCount(4);
            inspection.EntrySize.Should().Be(SevenZipPayloadSize);

            _extractor.ExtractArchive(inspection, destination);

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(LingoFileCount);
            Sha256(FindExtracted(destination, "resource.dat")).Should().Be(SevenZipResourceSha256);
        }

        [TestCase("LingoSplit.zip")]
        [TestCase("LingoSplit.z01")]
        public void should_extract_a_spanned_zip_from_either_end(string handedVolume)
        {
            // name.zip holds the end of the archive and name.z01 the start, but
            // the set is one unit whichever file the import is pointed at.
            var folder = GivenVolumeSet("LingoSplit.");
            var inspection = Subject.InspectImportUnit(Path.Combine(folder, handedVolume), true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            inspection.Should().NotBeNull();
            inspection.ArchivePath.Should().Be(Path.Combine(folder, "LingoSplit.zip"));
            inspection.Volumes.Should().HaveCount(2);
            inspection.EntrySize.Should().Be(SplitZipPayloadSize);

            _extractor.ExtractArchive(inspection, destination);

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(LingoFileCount);
            new FileInfo(FindExtracted(destination, "resource.dat")).Length.Should().Be(90000);
            Sha256(FindExtracted(destination, "resource.dat")).Should().Be(SplitZipResourceSha256);
        }

        [Test]
        public void should_find_a_split_set_inside_a_scene_release_folder()
        {
            // Volumes, checksum, nfo and a Sample folder with an archive of its
            // own: the shape of an ordinary scene release.
            var folder = GivenVolumeSet("Lingo.7z.", "Lingo.2021-GROUP");

            File.WriteAllText(Path.Combine(folder, "lingo.sfv"), "Lingo.7z.001 00000000");
            File.WriteAllText(Path.Combine(folder, "lingo.nfo"), "info");
            Directory.CreateDirectory(Path.Combine(folder, "Sample"));
            File.WriteAllText(Path.Combine(folder, "Sample", "sample.zip"), "not a real sample");

            var inspection = Subject.InspectImportUnit(folder, true);

            inspection.Should().NotBeNull();
            inspection.ArchivePath.Should().Be(Path.Combine(folder, "Lingo.7z.001"));
            inspection.Volumes.Should().HaveCount(4);
            inspection.EntrySize.Should().Be(SevenZipPayloadSize);
        }

        [Test]
        public void should_not_pick_between_two_archives_when_one_is_a_set()
        {
            var folder = GivenVolumeSet("Lingo.7z.");

            File.Copy(_archivePath, Path.Combine(folder, "Other.7z"));

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(folder, true));

            ex.Message.Should().Contain("Lingo.7z.001");
            ex.Message.Should().Contain("Other.7z");
        }

        [Test]
        public void should_leave_a_folder_with_a_game_file_next_to_a_set_to_the_folder_transfer()
        {
            var folder = GivenVolumeSet("Lingo.7z.");

            File.WriteAllText(Path.Combine(folder, "Game.nsp"), "nsp");

            Subject.InspectImportUnit(folder, true).Should().BeNull();
        }

        [Test]
        public void should_leave_out_a_set_whose_first_volume_is_ignored()
        {
            var folder = GivenVolumeSet("Lingo.7z.");

            Mocker.GetMock<IIgnoredExtensionService>()
                  .Setup(s => s.IsIgnored(It.IsAny<string>()))
                  .Returns<string>(p => Path.GetExtension(p) == ".001");

            Subject.InspectImportUnit(folder, true).Should().BeNull();
        }

        [TestCase("Rar5.multi.", "Rar5.multi.part01.rar")]
        [TestCase("Rar2.multi.", "Rar2.multi.rar")]
        [TestCase("Rar.multi.solid.", "Rar.multi.solid.part01.rar")]
        public void should_refuse_a_rar_set_holding_only_an_installer_and_say_which(string prefix, string firstVolume)
        {
            var folder = GivenVolumeSet(prefix);

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, firstVolume), true));

            ex.Message.Should().Contain(firstVolume);
            ex.Message.Should().Contain("Windows installers");
        }

        [Test]
        public void should_refuse_a_rar_set_with_no_rom_for_a_console_platform()
        {
            var folder = GivenVolumeSet("Rar5.multi.");

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, "Rar5.multi.part01.rar")));

            ex.Message.Should().Contain("Rar5.multi.part01.rar");
            ex.Message.Should().Contain("holds no game file that can be extracted for this platform");
        }

        [TestCase("Rar5.multi.")]
        [TestCase("Rar2.multi.")]
        [TestCase("Rar.multi.solid.")]
        public void should_extract_a_rar_set_through_every_volume(string prefix)
        {
            var folder = GivenVolumeSet(prefix);
            var volumeCount = Directory.GetFiles(folder).Length;
            var destination = Path.Combine(TempFolder, "Out");

            _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination);

            var files = Directory.GetFiles(destination, "*", SearchOption.AllDirectories);

            files.Should().HaveCount(3);
            new FileInfo(FindExtracted(destination, "test.exe")).Length.Should().Be(45056);
            new FileInfo(FindExtracted(destination, "test.jpg")).Length.Should().Be(40372);
            Sha256(FindExtracted(destination, "test.exe")).Should().Be(RarExeSha256);
            Sha256(FindExtracted(destination, "test.jpg")).Should().Be(RarJpgSha256);

            Directory.GetFiles(folder).Should().HaveCount(volumeCount);
            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_read_through_an_ignored_entry_of_a_solid_rar_so_the_rest_stays_intact()
        {
            // In a solid archive every entry is decoded from the state the one
            // before left. The .exe is the middle entry: skipping it unread
            // would turn the .jpg after it into garbage.
            var folder = GivenVolumeSet("Rar.multi.solid.");
            var destination = Path.Combine(TempFolder, "Out");

            Mocker.GetMock<IIgnoredExtensionService>()
                  .Setup(s => s.IsIgnored(It.IsAny<string>()))
                  .Returns<string>(p => Path.GetExtension(p) == ".exe");

            _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination);

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(2);
            Directory.GetFiles(destination, "test.exe", SearchOption.AllDirectories).Should().BeEmpty();
            Sha256(FindExtracted(destination, "test.jpg")).Should().Be(RarJpgSha256);
        }

        [Test]
        public void should_name_the_volume_missing_from_the_middle_of_a_rar_set()
        {
            var folder = GivenVolumeSet("Rar5.multi.");

            File.Delete(Path.Combine(folder, "Rar5.multi.part03.rar"));

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, "Rar5.multi.part01.rar"), true));

            ex.Message.Should().Contain("Rar5.multi.part01.rar");
            ex.Message.Should().Contain("incomplete");
            ex.Message.Should().Contain("Rar5.multi.part03.rar");
        }

        [Test]
        public void should_name_the_volume_missing_from_the_middle_of_a_split_7z()
        {
            var folder = GivenVolumeSet("Lingo.7z.");

            File.Delete(Path.Combine(folder, "Lingo.7z.002"));

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(folder, true));

            ex.Message.Should().Contain("Lingo.7z.001");
            ex.Message.Should().Contain("Lingo.7z.002");
        }

        [Test]
        public void should_notice_that_the_last_volume_of_a_rar_set_is_missing()
        {
            // No gap in the names, so only the archive itself can say it stops
            // short: the last file it holds continues in a volume that is not there.
            var folder = GivenVolumeSet("Rar5.multi.");

            File.Delete(Path.Combine(folder, "Rar5.multi.part06.rar"));

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, "Rar5.multi.part01.rar"), true));

            ex.Message.Should().Contain("Rar5.multi.part01.rar");
            ex.Message.Should().Contain("incomplete");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void should_refuse_a_rar_set_that_records_no_size_and_not_call_it_damaged(bool allowWholeArchive)
        {
            // Every file header says the size is not known (-1), and the files are
            // compressed the RAR 2.x way, which ends a file with no mark: only the
            // size says where the data stops. That is a limit of the format, not
            // damage, and the refusal says which, with the size of -1 never
            // reaching the free space check or the file record.
            var folder = GivenVolumeSet("Rar2.unknownsize.");

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, "Rar2.unknownsize.rar"), allowWholeArchive));

            ex.Message.Should().Contain("Rar2.unknownsize.rar");
            ex.Message.Should().Contain("does not record how large");
            ex.Message.Should().Contain("RAR 2.x");
            ex.Message.Should().NotContain("CRC");
        }

        [Test]
        public void should_take_a_compressed_rar_set_that_records_no_size_as_far_as_the_size_goes()
        {
            // The same payload is refused as nothing but installers, with or
            // without its sizes: what matters is that it is not refused for
            // recording none.
            var folder = GivenVolumeSet("Rar4.unknownsize.");

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, "Rar4.unknownsize.part01.rar"), true));

            ex.Message.Should().Contain("Windows installers");
            ex.Message.Should().NotContain("does not record how large");
        }

        [Test]
        public void should_extract_a_compressed_rar_set_that_records_no_size()
        {
            // RAR 3.x compression, every size field all ones (-1), seven volumes:
            // the shape of a scene set made from a pipe. Read to the end of its
            // data, and checked against the CRC that its headers record.
            var folder = GivenVolumeSet("Rar4.unknownsize.");
            var destination = Path.Combine(TempFolder, "Out");
            var inspection = GivenWholeArchiveInspection(folder);

            _extractor.ExtractArchive(inspection, destination);

            ShouldHoldTheRarPayload(destination);
            inspection.ExtractedSize.Should().Be(RarPayloadSize);
            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_extract_a_compressed_rar_that_records_no_size_without_the_large_file_flag()
        {
            var folder = GivenVolumeSet("Rar4.nolarge.");
            var destination = Path.Combine(TempFolder, "Out");

            _extractor.ExtractArchive(new GameArchiveInspection { ArchivePath = Path.Combine(folder, "Rar4.nolarge.rar"), ExtractWholeArchive = true }, destination);

            ShouldHoldTheRarPayload(destination);
        }

        [Test]
        public void should_extract_a_rar_5_set_that_records_no_size()
        {
            var folder = GivenVolumeSet("Rar5.unknownsize.");
            var destination = Path.Combine(TempFolder, "Out");

            _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination);

            ShouldHoldTheRarPayload(destination);
        }

        [Test]
        public void should_still_fail_a_compressed_rar_set_that_records_no_size_when_it_is_damaged()
        {
            var folder = GivenVolumeSet("Rar4.unknownsize.");
            var damaged = Path.Combine(folder, "Rar4.unknownsize.part03.rar");
            var bytes = File.ReadAllBytes(damaged);

            for (var i = 4000; i < 4400; i++)
            {
                bytes[i] ^= 0xFF;
            }

            File.WriteAllBytes(damaged, bytes);

            var destination = Path.Combine(TempFolder, "Out");

            Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination));

            Directory.Exists(destination + ".partial~").Should().BeFalse();
            Directory.Exists(destination).Should().BeFalse();
        }

        [Test]
        public void should_stop_writing_an_entry_of_no_recorded_size_before_the_disk_is_full()
        {
            var folder = GivenVolumeSet("Rar3.stored.");
            var destination = Path.Combine(TempFolder, "Out");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetAvailableSpace(It.IsAny<string>()))
                  .Returns(1000L);

            var ex = Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination));

            ex.Message.Should().Contain("flt-test.iso");
            ex.Message.Should().Contain("kept in reserve");
            Directory.Exists(destination + ".partial~").Should().BeFalse();
            Directory.Exists(destination).Should().BeFalse();
        }

        [TestCase("Rar5.multi.")]
        [TestCase("Rar2.multi.")]
        [TestCase("Rar.multi.solid.")]
        public void should_extract_a_rar_set_that_has_more_volumes_than_it_may_hold_open(string prefix)
        {
            // Six and seven volumes against room for two: every volume is evicted
            // and reopened at its position again and again, and the set still
            // reads through to the same bytes. A real set can run to hundreds.
            var folder = GivenVolumeSet(prefix);
            var volumeCount = Directory.GetFiles(folder).Length;
            var destination = Path.Combine(TempFolder, "Out");

            volumeCount.Should().BeGreaterThan(2);

            _extractor.OpenVolumeLimit = 2;
            _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination);

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(3);
            Sha256(FindExtracted(destination, "test.exe")).Should().Be(RarExeSha256);
            Sha256(FindExtracted(destination, "test.jpg")).Should().Be(RarJpgSha256);

            ShouldHoldNoVolumeOpen(folder);
        }

        [TestCase("Rar4.unknownsize.")]
        [TestCase("Rar5.unknownsize.")]
        public void should_extract_a_rar_set_that_records_no_size_with_room_for_two_volumes_only(string prefix)
        {
            // The first reads the volumes through the corrected headers
            // (PatchedVolumeStream), which sit on the pooled streams too.
            var folder = GivenVolumeSet(prefix);
            var destination = Path.Combine(TempFolder, "Out");

            _extractor.OpenVolumeLimit = 2;
            _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination);

            ShouldHoldTheRarPayload(destination);
            ShouldHoldNoVolumeOpen(folder);
        }

        [Test]
        public void should_inspect_a_rar_set_that_has_more_volumes_than_it_may_hold_open()
        {
            var folder = GivenVolumeSet("Rar5.multi.");

            Subject.OpenVolumeLimit = 2;

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, "Rar5.multi.part01.rar"), true));

            // Said of the entries, which are found by reading every volume's headers.
            ex.Message.Should().Contain("Windows installers");

            ShouldHoldNoVolumeOpen(folder);
        }

        [Test]
        public void should_inspect_a_split_7z_that_has_more_volumes_than_it_may_hold_open()
        {
            var folder = GivenVolumeSet("Lingo.7z.");
            var volumeCount = Directory.GetFiles(folder).Length;

            volumeCount.Should().BeGreaterThan(2);

            Subject.OpenVolumeLimit = 2;

            var inspection = Subject.InspectImportUnit(Path.Combine(folder, "Lingo.7z.001"), true);

            inspection.Should().NotBeNull();
            inspection.Volumes.Should().HaveCount(volumeCount);

            ShouldHoldNoVolumeOpen(folder);
        }

        [Test]
        public void should_close_every_volume_when_an_extraction_fails()
        {
            // A volume with a stretch of damaged bytes: the read fails part of the
            // way through the set, and the files it had open must not stay that way
            // (when the failure is running out of descriptors, the ones left open
            // would fail the next import of the folder as well).
            var folder = GivenVolumeSet("Rar4.unknownsize.");
            var damaged = Path.Combine(folder, "Rar4.unknownsize.part03.rar");
            var bytes = File.ReadAllBytes(damaged);

            for (var i = 4000; i < 4400; i++)
            {
                bytes[i] ^= 0xFF;
            }

            File.WriteAllBytes(damaged, bytes);

            _extractor.OpenVolumeLimit = 3;

            Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), Path.Combine(TempFolder, "Out")));

            ShouldHoldNoVolumeOpen(folder);
        }

        private static void ShouldHoldNoVolumeOpen(string folder)
        {
            // A file opened with FileShare.None is refused while any other handle
            // on it is open, on Windows and, through the file lock .NET takes, on
            // Linux and macOS too.
            foreach (var file in Directory.GetFiles(folder))
            {
                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                }
            }
        }

        private static void ShouldHoldTheRarPayload(string destination)
        {
            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(3);
            Sha256(FindExtracted(destination, "test.exe")).Should().Be(RarExeSha256);
            Sha256(FindExtracted(destination, "test.jpg")).Should().Be(RarJpgSha256);
            Sha256(FindExtracted(destination, "*.txt")).Should().Be(RarTxtSha256);
            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_take_a_stored_rar_set_that_records_no_size_and_size_it_by_its_volumes()
        {
            // The ISO of a scene release: stored, so its size is what its volumes
            // hold of it, and it must be that and not -1 that the free space check
            // and the file record are given.
            var folder = GivenVolumeSet("Rar3.stored.");

            var inspection = Subject.InspectImportUnit(Path.Combine(folder, "Rar3.stored.rar"), true);

            inspection.Should().NotBeNull();
            inspection.ExtractWholeArchive.Should().BeTrue();
            inspection.Volumes.Should().HaveCount(4);
            inspection.EntrySize.Should().Be(StoredReadmeSize + StoredIsoSize);
        }

        [Test]
        public void should_extract_a_stored_rar_set_that_records_no_size()
        {
            var folder = GivenVolumeSet("Rar3.stored.");
            var destination = Path.Combine(TempFolder, "Out");

            _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination);

            Directory.GetFiles(destination, "*", SearchOption.AllDirectories).Should().HaveCount(2);
            new FileInfo(FindExtracted(destination, "flt-test.iso")).Length.Should().Be(StoredIsoSize);
            Sha256(FindExtracted(destination, "flt-test.iso")).Should().Be(StoredIsoSha256);
            Sha256(FindExtracted(destination, "readme.nfo")).Should().Be(StoredReadmeSha256);
            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_extract_a_stored_rom_that_records_no_size_as_the_single_entry()
        {
            var folder = GivenVolumeSet("Rar3.storedrom.");

            var inspection = Subject.InspectImportUnit(Path.Combine(folder, "Rar3.storedrom.rar"));

            inspection.Should().NotBeNull();
            inspection.ExtractWholeArchive.Should().BeFalse();
            inspection.EntryName.Should().Be("Test Game.gba");
            inspection.EntrySize.Should().Be(StoredRomSize);

            var destination = Path.Combine(TempFolder, "Test Game.gba");

            _extractor.ExtractEntry(inspection, destination);

            new FileInfo(destination).Length.Should().Be(StoredRomSize);
            Sha256(destination).Should().Be(StoredRomSha256);
            File.Exists(destination + ".partial~").Should().BeFalse();
        }

        [Test]
        public void should_still_check_the_crc_of_a_stored_rar_set_that_records_no_size()
        {
            // Reading the bytes straight from the volumes is no excuse to skip the
            // check: damage in the middle of the ISO must not be imported.
            var folder = GivenVolumeSet("Rar3.stored.");
            var damaged = Path.Combine(folder, "Rar3.stored.r00");
            var bytes = File.ReadAllBytes(damaged);

            for (var i = 4000; i < 4100; i++)
            {
                bytes[i] ^= 0xFF;
            }

            File.WriteAllBytes(damaged, bytes);

            var destination = Path.Combine(TempFolder, "Out");

            var ex = Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(GivenWholeArchiveInspection(folder), destination));

            ex.Message.Should().Contain("failed its CRC check");
            ex.Message.Should().Contain("flt-test.iso");
            Directory.Exists(destination + ".partial~").Should().BeFalse();
            Directory.Exists(destination).Should().BeFalse();
        }

        [Test]
        public void should_say_a_rar_set_is_password_protected()
        {
            var folder = GivenVolumeSet("Rar.EncryptedParts.");

            var ex = Assert.Throws<GameArchiveExtractionException>(() => Subject.InspectImportUnit(Path.Combine(folder, "Rar.EncryptedParts.part01.rar"), true));

            ex.Message.Should().Contain("Rar.EncryptedParts.part01.rar");
            ex.Message.Should().Contain("password");
        }

        [Test]
        public void should_say_which_archive_is_damaged_and_leave_nothing_behind()
        {
            var folder = GivenVolumeSet("Rar5.multi.");
            var damaged = Path.Combine(folder, "Rar5.multi.part03.rar");
            var bytes = File.ReadAllBytes(damaged);

            for (var i = 4000; i < 4400; i++)
            {
                bytes[i] ^= 0xFF;
            }

            File.WriteAllBytes(damaged, bytes);

            var inspection = GivenWholeArchiveInspection(folder);
            var destination = Path.Combine(TempFolder, "Out");

            var ex = Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(inspection, destination));

            ex.Message.Should().Contain("Rar5.multi.part01.rar");
            Directory.Exists(destination + ".partial~").Should().BeFalse();
            Directory.Exists(destination).Should().BeFalse();
        }

        [Test]
        public void should_say_which_volume_went_missing_after_the_release_was_checked()
        {
            var folder = GivenVolumeSet("Lingo.7z.");
            var inspection = Subject.InspectImportUnit(folder, true);
            var destination = Path.Combine(TempFolder, "Lingo (2021)");

            File.Delete(Path.Combine(folder, "Lingo.7z.003"));

            var ex = Assert.Throws<GameArchiveExtractionException>(() => _extractor.ExtractArchive(inspection, destination));

            ex.Message.Should().Contain("Lingo.7z.003");
            Directory.Exists(destination + ".partial~").Should().BeFalse();
        }
    }
}
