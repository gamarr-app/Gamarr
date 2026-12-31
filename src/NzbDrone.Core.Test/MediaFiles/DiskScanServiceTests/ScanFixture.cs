using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Games;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.DiskScanServiceTests
{
    [TestFixture]
    public class ScanFixture : CoreTest<DiskScanService>
    {
        private Game _game;
        private string _rootFolder;
        private string _otherGameFolder;

        [SetUp]
        public void Setup()
        {
            _rootFolder = @"C:\Test\Games".AsOsAgnostic();
            _otherGameFolder = @"C:\Test\Games\OtherGame".AsOsAgnostic();
            var gameFolder = @"C:\Test\Games\Game".AsOsAgnostic();

            _game = Builder<Game>.CreateNew()
                .With(s => s.Path = gameFolder)
                                     .Build();

            // The scan is tested with the real reconciliation behind it.
            Mocker.SetConstant<IComponentFolderService>(Mocker.Resolve<ComponentFolderService>());
            Mocker.SetConstant<IGameFolderReconciler>(Mocker.Resolve<GameFolderReconciler>());

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetParentFolder(It.IsAny<string>()))
                  .Returns((string path) => Directory.GetParent(path).FullName);

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>(), null))
                  .Returns(_rootFolder);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(It.IsAny<int>()))
                  .Returns(new List<GameFile>());

            Mocker.GetMock<NzbDrone.Core.Games.Components.IGameComponentRepository>()
                  .Setup(s => s.GetByGame(It.IsAny<int>()))
                  .Returns(new List<NzbDrone.Core.Games.Components.GameComponent>());
        }

        private void GivenRootFolder(params string[] subfolders)
        {
            Mocker.GetMock<IDiskProvider>()
                .Setup(s => s.FolderExists(_rootFolder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_rootFolder))
                  .Returns(subfolders);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderEmpty(_rootFolder))
                  .Returns(subfolders.Empty());

            foreach (var folder in subfolders)
            {
                Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(folder))
                  .Returns(true);
            }
        }

        private void GivenGameFolder()
        {
            GivenRootFolder(_game.Path);
        }

        private void GivenPlatform(PlatformFamily platform)
        {
            _game.Platform = platform;
        }

        // Files plus their individual sizes, as a per-file platform sees them.
        private void GivenFilesWithSizes(params (string Name, long Size)[] files)
        {
            GivenFiles(files.Select(f => Path.Combine(_game.Path, f.Name).AsOsAgnostic()));

            foreach (var file in files)
            {
                var path = Path.Combine(_game.Path, file.Name).AsOsAgnostic();

                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetFileSize(path))
                      .Returns(file.Size);

                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FileExists(path))
                      .Returns(true);
            }

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(files.Sum(f => f.Size));
        }

        private void GivenExistingFiles(params GameFile[] files)
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(It.IsAny<int>()))
                  .Returns(files.ToList());
        }

        private void GivenFiles(IEnumerable<string> files)
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(It.IsAny<string>(), true))
                  .Returns(files.ToArray());
        }

        [Test]
        public void should_not_scan_if_game_root_folder_does_not_exist()
        {
            Subject.Scan(_game);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_game.Path, true), Times.Never());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_game.Path), Times.Never());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                .Verify(v => v.Clean(It.IsAny<Game>(), It.IsAny<List<string>>()), Times.Never());
        }

        [Test]
        public void should_not_scan_if_game_root_folder_is_empty()
        {
            GivenRootFolder();

            Subject.Scan(_game);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_game.Path, true), Times.Never());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_game.Path), Times.Never());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(It.IsAny<Game>(), It.IsAny<List<string>>()), Times.Never());
        }

        [Test]
        public void should_create_if_game_folder_does_not_exist_but_create_folder_enabled()
        {
            GivenRootFolder(_otherGameFolder);

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.CreateEmptyGameFolders)
                  .Returns(true);

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_game.Path), Times.Once());
        }

        [Test]
        public void should_create_folder_gamefile_when_folder_has_content()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "EXTRAS", "file1.iso").AsOsAgnostic(),
                           Path.Combine(_game.Path, "Extras", "file2.iso").AsOsAgnostic(),
                           Path.Combine(_game.Path, "EXTRAs", "file3.iso").AsOsAgnostic(),
                           Path.Combine(_game.Path, "ExTrAs", "file4.iso").AsOsAgnostic(),
                           Path.Combine(_game.Path, "Season 1", "s01e01.iso").AsOsAgnostic()
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            // Should create a single folder-based GameFile
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Game")), Times.Once());
        }

        [Test]
        public void should_update_existing_folder_gamefile_when_size_changed()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "file1.iso").AsOsAgnostic(),
                       });

            var existingFile = new GameFile { Id = 1, GameId = _game.Id, RelativePath = string.Empty, Size = 50000L };
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile> { existingFile });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            // Should update the existing folder-based GameFile with new size
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(gf => gf.Id == 1 && gf.Size == 100000L)), Times.Once());
        }

        [Test]
        public void should_recognise_a_folder_record_that_names_its_folder()
        {
            // A folder-as-file record stores the folder's own name, so there is
            // nothing on disk at <game folder>/<folder name>. Treating that as a
            // vanished subfolder unit would delete the record on every rescan,
            // and failing to recognise it as the folder record would add a
            // second one beside it.
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "file1.iso").AsOsAgnostic(),
                       });

            var existingFile = new GameFile { Id = 1, GameId = _game.Id, RelativePath = "Game", Size = 50000L };
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile> { existingFile });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(gf => gf.Id == 1 && gf.Size == 100000L)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_not_update_folder_gamefile_when_size_unchanged()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "file1.iso").AsOsAgnostic(),
                       });

            // Already carries the folder name, so there is nothing to normalise
            // either — the scan must not write the row at all.
            var existingFile = new GameFile { Id = 1, GameId = _game.Id, RelativePath = "Game", Size = 100000L };
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile> { existingFile });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            // Should not update if size is the same
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<GameFile>()), Times.Never());
        }

        // ---------------------------------------------------------------
        // Legacy folder-as-file rows: written before the folder name landed,
        // they store RelativePath = "". No migration rewrites them (games 215
        // and 216 on the live instance), and neither PUT /gamefile nor
        // RenameGameFileService will touch the field — so a rescan is the only
        // thing that can heal them.
        // ---------------------------------------------------------------

        private GameFile GivenLegacyFolderRow(long size)
        {
            var legacy = new GameFile
            {
                Id = 215,
                GameId = _game.Id,
                RelativePath = string.Empty,
                Size = size,
                DateAdded = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                Quality = new QualityModel(Quality.Repack),
                Languages = new List<Language> { Language.English },
                ReleaseGroup = "GRP",
                SceneName = "Some.Game.PC-GRP"
            };

            _game.GameFileId = legacy.Id;
            GivenExistingFiles(legacy);

            return legacy;
        }

        [Test]
        public void should_normalise_legacy_empty_folder_relative_path_on_scan()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "file1.iso").AsOsAgnostic(),
                       });

            var legacy = GivenLegacyFolderRow(100000L);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            // Size is unchanged, so the only reason to write is the path.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(gf =>
                      gf.Id == 215 &&
                      gf.RelativePath == "Game" &&
                      gf.Size == 100000L &&
                      gf.Quality.Quality == Quality.Repack &&
                      gf.Languages.Contains(Language.English) &&
                      gf.ReleaseGroup == "GRP" &&
                      gf.SceneName == "Some.Game.PC-GRP" &&
                      gf.DateAdded == new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc))), Times.Once());

            // Healing it must not look like a vanished path or a migration.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());

            legacy.RelativePath.Should().Be("Game");
        }

        [Test]
        public void should_heal_legacy_folder_row_and_size_in_one_write()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "file1.iso").AsOsAgnostic(),
                       });

            GivenLegacyFolderRow(50000L);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            // Both the path and the size moved; that is still one write.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(gf =>
                      gf.Id == 215 &&
                      gf.RelativePath == "Game" &&
                      gf.Size == 100000L)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<GameFile>()), Times.Once());
        }

        [Test]
        public void should_not_rewrite_folder_row_that_differs_only_in_case()
        {
            // IsFolder matches the folder name ordinal-case-insensitively, so
            // normalisation has to as well — otherwise a case-insensitive
            // filesystem gets a pointless write on every single rescan.
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "file1.iso").AsOsAgnostic(),
                       });

            GivenExistingFiles(new GameFile { Id = 1, GameId = _game.Id, RelativePath = "game", Size = 100000L });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<GameFile>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_not_create_if_game_folder_does_not_exist_and_create_folder_disabled()
        {
            GivenRootFolder(_otherGameFolder);

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.CreateEmptyGameFolders)
                  .Returns(false);

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_game.Path), Times.Never());
        }

        [Test]
        public void should_clean_but_not_create_gamefile_if_game_folder_does_not_exist()
        {
            GivenRootFolder(_otherGameFolder);

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.FolderExists(_game.Path), Times.Once());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(It.IsAny<Game>(), It.IsAny<List<string>>()), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());
        }

        [Test]
        public void should_delete_existing_gamefiles_when_folder_is_empty()
        {
            GivenGameFolder();

            // Folder exists but has no files
            GivenFiles(new List<string>());

            var existingFile = new GameFile { Id = 1, GameId = _game.Id, RelativePath = string.Empty };
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(_game.Id))
                  .Returns(new List<GameFile> { existingFile });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(existingFile, DeleteMediaFileReason.MissingFromDisk), Times.Once());
        }

        [Test]
        public void should_turn_a_file_record_into_the_folder_record_in_place()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.PC);
            GivenFilesWithSizes(("setup.exe", 100000L));

            var existingFile = new GameFile { Id = 1, GameId = _game.Id, RelativePath = "setup.exe", Size = 100000L };
            GivenExistingFiles(existingFile);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(f => f.Id == 1 && f.RelativePath == "Game")), Times.Once());

            // A delete would unmonitor the game, record it in history and notify.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());
        }

        [Test]
        public void should_keep_the_update_and_dlc_records_when_a_pc_game_gets_its_folder_record()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.PC);
            GivenFilesWithSizes(
                ("setup.exe", 2000L),
                ("patch.exe", 50L),
                ("DLC/extra.exe", 100L));
            GivenComponents((7, NzbDrone.Core.Games.Components.GameComponentType.Update));

            _game.GameFileId = 1;

            GivenExistingFiles(
                new GameFile { Id = 1, GameId = _game.Id, RelativePath = "setup.exe", Size = 2000 },
                new GameFile { Id = 2, GameId = _game.Id, RelativePath = "patch.exe", Size = 50, ComponentId = 7 },
                new GameFile { Id = 3, GameId = _game.Id, RelativePath = "DLC/extra.exe", Size = 100 });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(f => f.Id == 1 && f.RelativePath == "Game")), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_add_a_folder_record_for_a_pc_game_that_only_has_dlc_records()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.PC);
            GivenFilesWithSizes(("DLC/extra.exe", 100L));

            GivenExistingFiles(
                new GameFile { Id = 3, GameId = _game.Id, RelativePath = "DLC/extra.exe", Size = 100, ReleaseGroup = "DLCGRP" });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(f => f.RelativePath == "Game" && f.ReleaseGroup == null)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_publish_game_scanned_event()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "file1.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFolderSize(_game.Path))
                  .Returns(100000L);

            Subject.Scan(_game);

            Mocker.GetMock<IEventAggregator>()
                .Verify(v => v.PublishEvent(It.IsAny<GameScannedEvent>()), Times.Once());
        }

        [Test]
        public void should_move_versioned_nested_update_folder_into_updates_layout()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(_game.Path, "update_1.7.1", "update.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_game.Path))
                  .Returns(new[] { Path.Combine(_game.Path, "update_1.7.1").AsOsAgnostic() });

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.MoveFolder(
                      Path.Combine(_game.Path, "update_1.7.1").AsOsAgnostic(),
                      Path.Combine(_game.Path, "Updates", "v1.7.1").AsOsAgnostic(),
                      false), Times.Once());
        }

        [Test]
        public void should_finish_the_scan_when_a_nested_update_folder_cannot_be_moved()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.PC);

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(_game.Path, "update_1.7.1", "update.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_game.Path))
                  .Returns(new[] { Path.Combine(_game.Path, "update_1.7.1").AsOsAgnostic() });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.MoveFolder(It.IsAny<string>(), It.IsAny<string>(), false))
                  .Throws(new IOException("The folder is in use"));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(f => f.RelativePath == "Game")), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<GameScannedEvent>()), Times.Once());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_move_unversioned_folders_or_game_content()
        {
            GivenGameFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_game.Path))
                  .Returns(new[]
                  {
                      Path.Combine(_game.Path, "patch").AsOsAgnostic(),
                      Path.Combine(_game.Path, "DLC").AsOsAgnostic(),
                      Path.Combine(_game.Path, "data_1.5").AsOsAgnostic(),
                  });

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.MoveFolder(It.IsAny<string>(), It.IsAny<string>(), false), Times.Never());
        }

        [Test]
        public void should_adopt_untracked_component_folder_as_game_file()
        {
            GivenGameFolder();

            var updatesContainer = Path.Combine(_game.Path, "Updates").AsOsAgnostic();
            var updateDir = Path.Combine(_game.Path, "Updates", "v1.7.1").AsOsAgnostic();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(updateDir, "update.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(updatesContainer))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(updatesContainer))
                  .Returns(new[] { updateDir });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == Path.Combine("Updates", "v1.7.1") &&
                      gf.GameVersion.HasValue)), Times.Once());
        }

        [Test]
        public void should_not_adopt_component_folder_that_is_already_tracked()
        {
            GivenGameFolder();

            var updatesContainer = Path.Combine(_game.Path, "Updates").AsOsAgnostic();
            var updateDir = Path.Combine(_game.Path, "Updates", "v1.7.1").AsOsAgnostic();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(updateDir, "update.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(updatesContainer))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(updateDir))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(updatesContainer))
                  .Returns(new[] { updateDir });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(It.IsAny<int>()))
                  .Returns(new List<GameFile>
                  {
                      new GameFile { Id = 1, GameId = _game.Id, RelativePath = string.Empty },
                      new GameFile { Id = 2, GameId = _game.Id, RelativePath = Path.Combine("Updates", "v1.7.1") }
                  });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath.Contains("Updates"))), Times.Never());
        }

        [Test]
        public void should_adopt_folder_when_other_component_files_are_tracked()
        {
            // Regression (Sentry 7620897427): comparing the candidate against a
            // tracked file with a *different* relative path used to hit
            // PathEquals, which throws on non-rooted paths and aborted the
            // whole rescan.
            GivenGameFolder();

            var updatesContainer = Path.Combine(_game.Path, "Updates").AsOsAgnostic();
            var updateDir = Path.Combine(_game.Path, "Updates", "v1.7.1").AsOsAgnostic();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(updateDir, "update.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(updatesContainer))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(updatesContainer))
                  .Returns(new[] { updateDir });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(It.IsAny<int>()))
                  .Returns(new List<GameFile>
                  {
                      new GameFile { Id = 1, GameId = _game.Id, RelativePath = string.Empty },
                      new GameFile { Id = 2, GameId = _game.Id, RelativePath = Path.Combine("DLC", "Playable Character Pack - Aaravi and Milo") }
                  });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == Path.Combine("Updates", "v1.7.1"))), Times.Once());
        }

        private void GivenDlcSlot(string title)
        {
            Mocker.GetMock<NzbDrone.Core.Games.Components.IGameComponentRepository>()
                  .Setup(s => s.GetByGame(_game.Id))
                  .Returns(new List<NzbDrone.Core.Games.Components.GameComponent>
                  {
                      new NzbDrone.Core.Games.Components.GameComponent
                      {
                          Id = 12,
                          GameId = _game.Id,
                          ComponentType = NzbDrone.Core.Games.Components.GameComponentType.Dlc,
                          Key = "igdb:111",
                          Title = title
                      }
                  });
        }

        [Test]
        public void should_split_bundled_dlc_folder_matching_metadata_slot_with_packaged_payload()
        {
            GivenGameFolder();
            GivenDlcSlot("The Blood Price");

            var dlcDir = Path.Combine(_game.Path, "The.Blood.Price.DLC").AsOsAgnostic();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(dlcDir, "dlc.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_game.Path))
                  .Returns(new[] { dlcDir });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(dlcDir, false))
                  .Returns(new[] { Path.Combine(dlcDir, "dlc.iso").AsOsAgnostic() });

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.MoveFolder(
                      dlcDir,
                      Path.Combine(_game.Path, "DLC", "The.Blood.Price.DLC").AsOsAgnostic(),
                      false), Times.Once());
        }

        [Test]
        public void should_not_split_matching_folder_without_packaged_payload()
        {
            GivenGameFolder();
            GivenDlcSlot("The Blood Price");

            var dlcDir = Path.Combine(_game.Path, "The.Blood.Price.DLC").AsOsAgnostic();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(dlcDir, "content.pak").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_game.Path))
                  .Returns(new[] { dlcDir });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(dlcDir, false))
                  .Returns(new[] { Path.Combine(dlcDir, "content.pak").AsOsAgnostic() });

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.MoveFolder(It.IsAny<string>(), It.IsAny<string>(), false), Times.Never());
        }

        [Test]
        public void should_not_split_folder_that_matches_no_dlc_slot()
        {
            GivenGameFolder();
            GivenDlcSlot("The Blood Price");

            var otherDir = Path.Combine(_game.Path, "soundtrack").AsOsAgnostic();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_game.Path, "game.iso").AsOsAgnostic(),
                           Path.Combine(otherDir, "music.iso").AsOsAgnostic(),
                       });

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_game.Path))
                  .Returns(new[] { otherDir });

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.MoveFolder(It.IsAny<string>(), It.IsAny<string>(), false), Times.Never());
        }

        // ---------------------------------------------------------------
        // Per-file granularity on console platforms (one packaged file IS
        // one game) vs folder granularity on PC (a repack is dozens of parts
        // of one install).
        // ---------------------------------------------------------------

        [Test]
        public void should_track_single_console_file_as_its_own_record()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("Kirby and the Forgotten Land [v0].nsp", 6169789825L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == "Kirby and the Forgotten Land [v0].nsp" &&
                      gf.Size == 6169789825L)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Game")), Times.Never());
        }

        [Test]
        public void should_track_base_and_update_as_separate_records_with_individual_sizes()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(
                ("Pokemon Let's Go, Pikachu! [010003F003A34000][v0].nsp", 4465458938L),
                ("Pokemon Let's Go, Pikachu! [010003F003A34800][v131072].nsp", 35598272L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.Size == 4465458938L)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.Size == 35598272L)), Times.Once());

            // The bug: 4465458938 + 35598272 collapsed into one folder row.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.Size == 4501057210L)), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Game")), Times.Never());
        }

        [Test]
        public void should_treat_generic_nintendo_family_platform_as_per_file()
        {
            // Game 55 on the live instance is stored as plain `nintendo`, not
            // `nintendoSwitch` — an equality check against Switch would leave
            // it broken while appearing to work.
            GivenGameFolder();
            GivenPlatform(PlatformFamily.Nintendo);
            GivenFilesWithSizes(("Pokemon Let's Go, Pikachu! [v0].nsp", 4465458938L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == "Pokemon Let's Go, Pikachu! [v0].nsp" &&
                      gf.Size == 4465458938L)), Times.Once());
        }

        [TestCase(PlatformFamily.NintendoSwitch)]
        [TestCase(PlatformFamily.Nintendo)]
        [TestCase(PlatformFamily.NintendoGBA)]
        [TestCase(PlatformFamily.PlayStation)]
        [TestCase(PlatformFamily.SonyPSVita)]
        [TestCase(PlatformFamily.Xbox)]
        [TestCase(PlatformFamily.Sega)]
        [TestCase(PlatformFamily.Atari)]
        public void should_track_per_file_for_console_families(PlatformFamily platform)
        {
            GivenGameFolder();
            GivenPlatform(platform);
            GivenFilesWithSizes(("game.iso", 500L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "game.iso")), Times.Once());
        }

        [TestCase(PlatformFamily.PC)]
        [TestCase(PlatformFamily.Linux)]
        [TestCase(PlatformFamily.Mac)]
        [TestCase(PlatformFamily.Unknown)]
        public void should_keep_single_folder_record_for_non_console_platforms(PlatformFamily platform)
        {
            // The original motivation for folder records: a PC repack is
            // dozens of parts of one installation, not dozens of games.
            GivenGameFolder();
            GivenPlatform(platform);
            GivenFilesWithSizes(
                ("setup.exe", 1000L),
                ("data-1.bin", 2000L),
                ("data-2.bin", 3000L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == "Game" &&
                      gf.Size == 6000L)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath != "Game")), Times.Never());
        }

        [TestCase(PlatformFamily.SonyPS5, "PPSA01234-app0/eboot.bin")]
        [TestCase(PlatformFamily.PlayStation, "PPSA01234-app0/sce_sys/param.json")]
        [TestCase(PlatformFamily.SonyPS3, "PS3_GAME/USRDIR/data.bin")]
        [TestCase(PlatformFamily.Sega, "game.cue")]
        public void should_keep_a_dumped_game_or_disc_set_as_one_folder_record(PlatformFamily platform, string marker)
        {
            GivenGameFolder();
            GivenPlatform(platform);
            GivenFilesWithSizes(
                (marker, 10L),
                ("data-1.bin", 2000L),
                ("data-2.bin", 3000L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Game" && gf.Size == 5010L)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath != "Game")), Times.Never());
        }

        [Test]
        public void should_turn_the_per_file_records_of_a_dumped_game_back_into_one()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.SonyPS5);
            GivenFilesWithSizes(
                ("eboot.bin", 10L),
                ("data-1.bin", 2000L));

            _game.GameFileId = 2;

            GivenExistingFiles(
                new GameFile { Id = 1, GameId = _game.Id, RelativePath = "eboot.bin", Size = 10 },
                new GameFile { Id = 2, GameId = _game.Id, RelativePath = "data-1.bin", Size = 2000 });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(f => f.Id == 2 && f.RelativePath == "Game" && f.Size == 2010L)), Times.Once());

            // Database only: the files are the game, and nothing may be recycled.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.NoLinkedEpisodes), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());
        }

        private void GivenComponents(params (int Id, NzbDrone.Core.Games.Components.GameComponentType Type)[] slots)
        {
            Mocker.GetMock<NzbDrone.Core.Games.Components.IGameComponentRepository>()
                  .Setup(s => s.GetByGame(It.IsAny<int>()))
                  .Returns(slots.Select(c => new NzbDrone.Core.Games.Components.GameComponent
                  {
                      Id = c.Id,
                      ComponentType = c.Type,
                      Key = $"import:{c.Id}"
                  }).ToList());
        }

        [Test]
        public void should_keep_the_dlc_records_beside_a_dumped_game()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.SonyPS5);
            GivenFilesWithSizes(
                ("eboot.bin", 10L),
                ("data-1.bin", 2000L),
                ("DLC/extra.bin", 100L),
                ("addon.pkg", 50L));
            GivenComponents(
                (5, NzbDrone.Core.Games.Components.GameComponentType.Base),
                (7, NzbDrone.Core.Games.Components.GameComponentType.Dlc));

            _game.GameFileId = 1;

            // The base records are linked to the base slot; one DLC record is told
            // by its folder, the other by its slot.
            GivenExistingFiles(
                new GameFile { Id = 1, GameId = _game.Id, RelativePath = "eboot.bin", Size = 10, ComponentId = 5 },
                new GameFile { Id = 2, GameId = _game.Id, RelativePath = "data-1.bin", Size = 2000, ComponentId = 5 },
                new GameFile { Id = 3, GameId = _game.Id, RelativePath = "DLC/extra.bin", Size = 100 },
                new GameFile { Id = 4, GameId = _game.Id, RelativePath = "addon.pkg", Size = 50, ComponentId = 7 });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.Is<GameFile>(f => f.Id == 2), DeleteMediaFileReason.NoLinkedEpisodes), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.Is<GameFile>(f => f.Id != 2), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(f => f.Id == 1 && f.RelativePath == "Game")), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(f => f.Id != 1)), Times.Never());
        }

        [Test]
        public void should_point_a_dumped_game_back_at_its_base_record_from_a_component()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.SonyPS5);
            GivenFilesWithSizes(
                ("eboot.bin", 10L),
                ("DLC/extra.bin", 100L));

            _game.GameFileId = 3;

            GivenExistingFiles(
                new GameFile { Id = 1, GameId = _game.Id, RelativePath = "eboot.bin", Size = 10 },
                new GameFile { Id = 3, GameId = _game.Id, RelativePath = "DLC/extra.bin", Size = 100 });

            Subject.Scan(_game);

            Mocker.GetMock<IGameService>()
                  .Verify(v => v.UpdateGame(It.Is<Game>(g => g.GameFileId == 1)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_add_a_folder_record_for_a_dumped_game_that_only_has_component_records()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.SonyPS5);
            GivenFilesWithSizes(
                ("eboot.bin", 10L),
                ("DLC/extra.bin", 100L));

            GivenExistingFiles(
                new GameFile { Id = 3, GameId = _game.Id, RelativePath = "DLC/extra.bin", Size = 100 });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(f => f.RelativePath == "Game")), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<GameFile>()), Times.Never());
        }

        [TestCase("DLC/Pack/sce_sys/param.json")]
        [TestCase("Updates/1.04/eboot.bin")]
        public void should_not_take_a_component_for_a_dumped_base_game(string marker)
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.SonyPS5);
            GivenFilesWithSizes(
                ("game.iso", 500L),
                (marker, 10L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(f => f.RelativePath == "game.iso")), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(f => f.RelativePath == "Game")), Times.Never());
        }

        [Test]
        public void should_not_destroy_existing_file_record_on_console_rescan()
        {
            // Regression: game 60 (Kirby) came in file-granular via download
            // import and every rescan used to delete that record and replace
            // it with a folder record summing base + update.
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(
                ("Kirby and the Forgotten Land [v0].nsp", 6169789825L),
                ("Kirby and the Forgotten Land [v65536][1.1.0][UPD].nsp", 50953289L));

            var existing = new GameFile
            {
                Id = 145,
                GameId = _game.Id,
                RelativePath = "Kirby and the Forgotten Land [v0].nsp",
                Size = 6169789825L
            };

            _game.GameFileId = existing.Id;
            GivenExistingFiles(existing);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Game")), Times.Never());

            // Untouched size means no needless write; the update gets its own row.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<GameFile>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == "Kirby and the Forgotten Land [v65536][1.1.0][UPD].nsp" &&
                      gf.Size == 50953289L)), Times.Once());
        }

        [Test]
        public void should_track_byte_identical_duplicate_files_as_separate_records()
        {
            // Two files, same size, different names: reconciliation keys on
            // relative path, so neither is silently dropped.
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(
                ("Kirby and the Forgotten Land [01004D300C5AE000][v0][Base].nsp", 6169789825L),
                ("Kirby and the Forgotten Land [v0].nsp", 6169789825L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == "Kirby and the Forgotten Land [01004D300C5AE000][v0][Base].nsp")), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == "Kirby and the Forgotten Land [v0].nsp")), Times.Once());
        }

        [Test]
        public void should_explode_folder_record_into_per_file_records_on_console_platform()
        {
            // Repair path for game 55 (Pokémon): one folder record whose size
            // is base + update becomes two records with their real sizes. The
            // folder row is repurposed for the base rather than deleted, so
            // Game.GameFileId keeps pointing at the base.
            GivenGameFolder();
            GivenPlatform(PlatformFamily.Nintendo);
            GivenFilesWithSizes(
                ("Pokemon Let's Go, Pikachu! [010003F003A34000][v0].nsp", 4465458938L),
                ("Pokemon Let's Go, Pikachu! [010003F003A34800][v131072].nsp", 35598272L));

            var folderRecord = new GameFile
            {
                Id = 146,
                GameId = _game.Id,
                RelativePath = string.Empty,
                Size = 4501057210L,
                SceneName = "Pokemon.Lets.Go.Pikachu.NSW-GRP"
            };

            _game.GameFileId = folderRecord.Id;
            GivenExistingFiles(folderRecord);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(gf =>
                      gf.Id == 146 &&
                      gf.RelativePath == "Pokemon Let's Go, Pikachu! [010003F003A34000][v0].nsp" &&
                      gf.Size == 4465458938L &&
                      gf.SceneName == "Pokemon.Lets.Go.Pikachu.NSW-GRP")), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf =>
                      gf.RelativePath == "Pokemon Let's Go, Pikachu! [010003F003A34800][v131072].nsp" &&
                      gf.Size == 35598272L)), Times.Once());

            // The folder row is recycled, never deleted — deleting it would
            // null out Game.GameFileId.
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_remove_a_surplus_folder_record_only_after_the_game_points_at_a_file()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("game.nsp", 1000));

            _game.GameFileId = 1;

            GivenExistingFiles(
                new GameFile { Id = 1, GameId = _game.Id, RelativePath = "Game", Size = 1000 },
                new GameFile { Id = 2, GameId = _game.Id, RelativePath = "game.nsp", Size = 1000 });

            var pointerAtDelete = 0;

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()))
                  .Callback(() => pointerAtDelete = _game.GameFileId);

            Subject.Scan(_game);

            pointerAtDelete.Should().Be(2);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.NoLinkedEpisodes), Times.Once());
        }

        [Test]
        public void should_delete_per_file_record_whose_file_vanished()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("kept.nsp", 100L));

            var gone = new GameFile { Id = 7, GameId = _game.Id, RelativePath = "gone.nsp", Size = 200L };
            var kept = new GameFile { Id = 8, GameId = _game.Id, RelativePath = "kept.nsp", Size = 100L };

            GivenExistingFiles(gone, kept);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(gone, DeleteMediaFileReason.MissingFromDisk), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(kept, It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_update_size_of_existing_per_file_record_when_it_changed()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("game.nsp", 900L));

            var existing = new GameFile { Id = 3, GameId = _game.Id, RelativePath = "game.nsp", Size = 100L };
            GivenExistingFiles(existing);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.Is<GameFile>(gf => gf.Id == 3 && gf.Size == 900L)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());
        }

        [Test]
        public void should_leave_tracked_component_subfolder_alone_on_console_platform()
        {
            // Updates/<version> is its own unit; files inside it must not also
            // get per-file records.
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);

            var updateDir = Path.Combine(_game.Path, "Updates", "v1.1.0").AsOsAgnostic();

            GivenFilesWithSizes(
                ("game.nsp", 900L),
                (Path.Combine("Updates", "v1.1.0", "update.nsp"), 50L));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(updateDir))
                  .Returns(true);

            GivenExistingFiles(new GameFile
            {
                Id = 4,
                GameId = _game.Id,
                RelativePath = Path.Combine("Updates", "v1.1.0"),
                Size = 50L
            });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "game.nsp")), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath.Contains("Updates"))), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_repoint_dangling_primary_file_at_base_record()
        {
            // With N records per game, Game.GameFileId can name a row that has
            // since been deleted (its file vanished). Leaving it dangling makes
            // the game look file-less while its files sit on disk.
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(
                ("base.nsp", 900L),
                ("update.nsp", 50L));

            _game.GameFileId = 99;

            GivenExistingFiles(
                new GameFile { Id = 8, GameId = _game.Id, RelativePath = "base.nsp", Size = 900L },
                new GameFile { Id = 9, GameId = _game.Id, RelativePath = "update.nsp", Size = 50L });

            Subject.Scan(_game);

            Mocker.GetMock<IGameService>()
                  .Verify(v => v.UpdateGame(It.Is<Game>(g => g.GameFileId == 8)), Times.Once());
        }

        [Test]
        public void should_not_touch_primary_file_that_still_names_a_tracked_record()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(
                ("base.nsp", 900L),
                ("update.nsp", 50L));

            _game.GameFileId = 9;

            GivenExistingFiles(
                new GameFile { Id = 8, GameId = _game.Id, RelativePath = "base.nsp", Size = 900L },
                new GameFile { Id = 9, GameId = _game.Id, RelativePath = "update.nsp", Size = 50L });

            Subject.Scan(_game);

            Mocker.GetMock<IGameService>()
                  .Verify(v => v.UpdateGame(It.IsAny<Game>()), Times.Never());
        }

        [Test]
        public void should_fall_back_to_folder_record_on_console_platform_without_recognisable_game_files()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("readme.txt", 10L));

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Game" && gf.Size == 10L)), Times.Once());
        }

        [TestCase(PlatformFamily.PC)]
        [TestCase(PlatformFamily.PlayStation)]
        public void should_track_a_file_once_when_two_scans_overlap(PlatformFamily platform)
        {
            var records = new List<GameFile>();

            GivenGameFolder();
            GivenPlatform(platform);
            GivenFilesWithSizes(("game.iso", 1000));

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByGame(It.IsAny<int>()))
                  .Returns(() =>
                  {
                      lock (records)
                      {
                          return records.ToList();
                      }
                  });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.Add(It.IsAny<GameFile>()))
                  .Returns((GameFile file) =>
                  {
                      // Long enough for an overlapping scan to read the records first.
                      Thread.Sleep(200);

                      lock (records)
                      {
                          file.Id = records.Count + 1;
                          records.Add(file);
                      }

                      return file;
                  });

            var subject = Subject;

            Task.WaitAll(Task.Run(() => subject.Scan(_game)), Task.Run(() => subject.Scan(_game)));

            records.Should().ContainSingle();
        }

        [Test]
        public void should_remove_duplicate_records_and_keep_the_primary_file()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.PlayStation);
            GivenFilesWithSizes(("game.iso", 1000));

            _game.GameFileId = 2;

            GivenExistingFiles(
                new GameFile { Id = 1, GameId = _game.Id, RelativePath = "game.iso", Size = 1000 },
                new GameFile { Id = 2, GameId = _game.Id, RelativePath = "game.iso", Size = 1000 });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.Is<GameFile>(f => f.Id == 1), DeleteMediaFileReason.NoLinkedEpisodes), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.Is<GameFile>(f => f.Id == 2), It.IsAny<DeleteMediaFileReason>()), Times.Never());
        }

        [Test]
        public void should_complete_scan_if_game_folder_is_removed_while_cleaning_media_files()
        {
            GivenGameFolder();

            var gameFolderDeleted = false;

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_game.Path))
                  .Returns(() => !gameFolderDeleted);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_game.Path, true))
                  .Returns(() => gameFolderDeleted ? throw new DirectoryNotFoundException() : Array.Empty<string>());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Setup(s => s.Clean(_game, It.IsAny<List<string>>()))
                  .Callback(() => gameFolderDeleted = true);

            Subject.Scan(_game);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<GameScannedEvent>(c => c.Game == _game && c.PossibleExtraFiles.Count == 0)), Times.Once());
        }

        [Test]
        public void should_not_scan_for_extra_files_after_deleting_empty_game_folder()
        {
            GivenGameFolder();

            var gameFolderDeleted = false;

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.DeleteEmptyFolders)
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_game.Path))
                  .Returns(() => !gameFolderDeleted);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderEmpty(_game.Path))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.DeleteFolder(_game.Path, true))
                  .Callback(() => gameFolderDeleted = true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_game.Path, true))
                  .Returns(() => gameFolderDeleted ? throw new DirectoryNotFoundException() : Array.Empty<string>());

            Subject.Scan(_game);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.DeleteFolder(_game.Path, true), Times.Once());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_game.Path, true), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<GameScannedEvent>(c => c.Game == _game && c.PossibleExtraFiles.Count == 0)), Times.Once());
        }

        private string GivenVanishedFile(string name)
        {
            var path = Path.Combine(_game.Path, name);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(path))
                  .Throws<FileNotFoundException>();

            return path;
        }

        private void VerifyNothingDeleted()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<GameFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.DeleteFile(It.IsAny<string>()), Times.Never());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.DeleteFolder(It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_record_the_other_files_when_one_vanishes_during_the_scan()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("Base.nsp", 100), ("Gone.nsp", 50));
            GivenVanishedFile("Gone.nsp");

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Base.nsp" && gf.Size == 100)), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Once());

            VerifyNothingDeleted();
        }

        [Test]
        public void should_keep_the_records_when_every_listed_file_vanishes_during_the_scan()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("Gone.nsp", 50));
            GivenVanishedFile("Gone.nsp");
            GivenExistingFiles(new GameFile { Id = 7, GameId = _game.Id, RelativePath = "Game", Size = 50 });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());

            VerifyNothingDeleted();
        }

        [Test]
        public void should_not_swallow_other_errors_reading_a_file_size()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFilesWithSizes(("Base.nsp", 100));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFileSize(Path.Combine(_game.Path, "Base.nsp")))
                  .Throws<IOException>();

            Assert.Throws<IOException>(() => Subject.Scan(_game));
        }

        [Test]
        public void should_neither_record_nor_delete_a_console_game_file_that_cannot_be_opened()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.NintendoSwitch);
            GivenFiles(new[] { Path.Combine(_game.Path, "Pok\uFFFDmon.xci") });

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.DeleteEmptyFolders)
                  .Returns(true);

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.IsAny<GameFile>()), Times.Never());

            VerifyNothingDeleted();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_still_record_a_pc_game_folder_holding_a_file_that_cannot_be_opened()
        {
            GivenGameFolder();
            GivenPlatform(PlatformFamily.PC);
            GivenFiles(new[] { Path.Combine(_game.Path, "Pok\uFFFDmon.pak") });

            Subject.Scan(_game);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<GameFile>(gf => gf.RelativePath == "Game")), Times.Once());

            VerifyNothingDeleted();
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
