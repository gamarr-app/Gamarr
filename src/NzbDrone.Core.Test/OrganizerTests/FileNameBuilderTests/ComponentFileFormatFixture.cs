using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Games.Translations;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.OrganizerTests.FileNameBuilderTests
{
    /// <summary>
    /// Update and DLC files can have their own naming formats (#271). Blank
    /// formats must change nothing, and a token with no value for a file must
    /// vanish together with the brackets and separators around it.
    /// </summary>
    [TestFixture]
    public class ComponentFileFormatFixture : CoreTest<FileNameBuilder>
    {
        private NamingConfig _namingConfig;
        private Game _game;
        private GameFile _gameFile;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IComponentNameResolver>(Mocker.Resolve<ComponentNameResolver>());
            Mocker.SetConstant<IRomFileNameBuilder>(Mocker.Resolve<RomFileNameBuilder>());

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameGames = true;
            _namingConfig.StandardGameFormat = "{Game Title} ({Release Year})";

            _game = new Game { Title = "Kirby", Year = 2022 };
            _gameFile = new GameFile { Quality = new QualityModel(Quality.Retail), RelativePath = "Kirby.nsp" };

            Mocker.GetMock<INamingConfigService>()
                  .Setup(x => x.GetConfig())
                  .Returns(_namingConfig);

            Mocker.GetMock<IQualityDefinitionService>()
                  .Setup(x => x.Get(It.IsAny<Quality>()))
                  .Returns<Quality>(quality => Quality.DefaultQualityDefinitions.Single(x => x.Quality == quality));

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(x => x.All())
                  .Returns(new List<CustomFormat>());

            Mocker.GetMock<IGameTranslationService>()
                  .Setup(x => x.GetAllTranslationsForGameMetadata(It.IsAny<int>()))
                  .Returns(new List<GameTranslation>());
        }

        private string Build(ComponentNameContext component)
        {
            return Subject.BuildFileName(_game, _gameFile, _namingConfig, new List<CustomFormat>(), component);
        }

        [Test]
        public void default_config_has_blank_component_formats()
        {
            NamingConfig.Default.UpdateFileFormat.Should().BeEmpty();
            NamingConfig.Default.DlcFileFormat.Should().BeEmpty();
        }

        [Test]
        public void blank_formats_name_components_like_the_base_game()
        {
            var baseName = Build(null);

            baseName.Should().Be("Kirby (2022)");
            Build(ComponentNameContext.ForUpdate(new GameVersion(1, 5))).Should().Be(baseName);
            Build(ComponentNameContext.ForDlc("The Expansion")).Should().Be(baseName);
        }

        [Test]
        public void null_formats_from_an_old_api_client_are_blank()
        {
            _namingConfig.UpdateFileFormat = null;
            _namingConfig.DlcFileFormat = null;

            Build(ComponentNameContext.ForUpdate(new GameVersion(1, 5))).Should().Be("Kirby (2022)");
        }

        [Test]
        public void should_name_an_update_inside_the_updates_folder()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";

            Build(ComponentNameContext.ForUpdate(new GameVersion(1, 5)))
                .Should().Be(Path.Combine("Updates", "Kirby - v1.5"));
        }

        [Test]
        public void should_name_a_dlc_inside_the_dlc_folder_by_its_title()
        {
            _namingConfig.DlcFileFormat = "{DLC Title}";

            Build(ComponentNameContext.ForDlc("Kirby: The Expansion"))
                .Should().Be(Path.Combine("DLC", "Kirby - The Expansion"));
        }

        [Test]
        public void should_support_clean_title()
        {
            _namingConfig.DlcFileFormat = "{DLC CleanTitle}";

            Build(ComponentNameContext.ForDlc("The Expansion: Pack"))
                .Should().Be(Path.Combine("DLC", "The Expansion Pack"));
        }

        [Test]
        public void should_support_truncation()
        {
            _namingConfig.DlcFileFormat = "{DLC Title:8}";

            Build(ComponentNameContext.ForDlc("The Expansion Pack"))
                .Should().Be(Path.Combine("DLC", "The E..."));
        }

        [TestCase("Updates/{Game Title} - {Update Version}")]
        [TestCase("updates\\{Game Title} - {Update Version}")]
        public void should_not_double_the_unit_folder_when_the_format_has_it(string format)
        {
            _namingConfig.UpdateFileFormat = format;

            Build(ComponentNameContext.ForUpdate(new GameVersion(2, 0)))
                .Should().Be(Path.Combine("Updates", "Kirby - v2.0"));
        }

        [Test]
        public void should_allow_subfolders_under_the_unit_folder()
        {
            _namingConfig.UpdateFileFormat = "{Update Version}/{Game Title}";

            Build(ComponentNameContext.ForUpdate(new GameVersion(1, 5)))
                .Should().Be(Path.Combine("Updates", "v1.5", "Kirby"));
        }

        [Test]
        public void should_not_leave_empty_brackets_or_doubled_separators_for_an_unknown_version()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - [{Update Version}] - ({Release Year})";

            Build(ComponentNameContext.ForUpdate(null))
                .Should().Be(Path.Combine("Updates", "Kirby - (2022)"));
        }

        [Test]
        public void should_drop_an_optional_token_group_that_has_no_value()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} {[Update Version]}";

            Build(ComponentNameContext.ForUpdate(new GameVersion()))
                .Should().Be(Path.Combine("Updates", "Kirby"));
        }

        [Test]
        public void should_fall_back_to_the_standard_format_when_the_whole_format_is_unknown()
        {
            _namingConfig.UpdateFileFormat = "{Update Version}";

            Build(ComponentNameContext.ForUpdate(null)).Should().Be("Kirby (2022)");
        }

        [Test]
        public void component_tokens_are_blank_for_the_wrong_kind_of_component()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} {DLC Title} {Update Version}";
            _namingConfig.DlcFileFormat = "{Game Title} {DLC Title} {Update Version}";

            Build(ComponentNameContext.ForUpdate(new GameVersion(1, 5))).Should().Be(Path.Combine("Updates", "Kirby v1.5"));
            Build(ComponentNameContext.ForDlc("Pack")).Should().Be(Path.Combine("DLC", "Kirby Pack"));
        }

        [Test]
        public void should_leave_the_base_game_on_the_standard_format()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";
            _namingConfig.DlcFileFormat = "{DLC Title}";

            Build(null).Should().Be("Kirby (2022)");
        }

        [Test]
        public void should_never_leave_the_game_folder()
        {
            _namingConfig.DlcFileFormat = "../../{DLC Title}";

            Build(ComponentNameContext.ForDlc("Pack")).Should().Be(Path.Combine("DLC", "Pack"));
        }

        [Test]
        public void should_keep_ownfoil_names_whatever_the_component_formats_say()
        {
            _namingConfig.RenameProfile = RenameProfile.SwitchOwnfoil;
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";
            _gameFile.OriginalFilePath = "Kirby and the Forgotten Land [01004D300C5AE800][v65536][1.1.0][UPD].nsp";

            Build(ComponentNameContext.ForUpdate(new GameVersion(1, 1)))
                .Should().Be("Kirby and the Forgotten Land [01004D300C5AE800][v65536][1.1.0][UPD]");
        }

        [Test]
        public void should_not_use_component_formats_when_renaming_is_off()
        {
            _namingConfig.RenameGames = false;
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";
            _gameFile.RelativePath = "Updates/v1.5/Kirby.Update.v1.5.nsp";

            Subject.BuildFileName(_game, _gameFile).Should().Be("Kirby.Update.v1.5");
        }

        // The rename path: a stored file is looked up, not told what it is.

        [Test]
        public void rename_should_read_an_update_from_its_unit_folder()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";
            _gameFile.RelativePath = "Updates/v2.0/Kirby.nsp";

            Subject.BuildFileName(_game, _gameFile).Should().Be(Path.Combine("Updates", "Kirby - v2.0"));
        }

        [Test]
        public void rename_should_prefer_the_version_recorded_on_the_file()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";
            _gameFile.RelativePath = "Updates/Kirby update.nsp";
            _gameFile.GameVersion = new GameVersion(1, 1, 3);

            Subject.BuildFileName(_game, _gameFile).Should().Be(Path.Combine("Updates", "Kirby - v1.1.3"));
        }

        [Test]
        public void rename_should_use_the_linked_dlc_components_title()
        {
            _namingConfig.DlcFileFormat = "{DLC Title}";
            _gameFile.RelativePath = "DLC/whatever.nsp";
            _gameFile.ComponentId = 7;

            Mocker.GetMock<IGameComponentRepository>()
                  .Setup(r => r.Find(7))
                  .Returns(new GameComponent { Id = 7, ComponentType = GameComponentType.Dlc, Key = "igdb:5", Title = "The Expansion" });

            Subject.BuildFileName(_game, _gameFile).Should().Be(Path.Combine("DLC", "The Expansion"));
        }

        [Test]
        public void rename_should_drop_the_extension_of_a_dlc_known_only_from_its_file()
        {
            _namingConfig.DlcFileFormat = "{DLC Title}";
            _gameFile.RelativePath = "DLC/Beach Pack.nsp";
            _gameFile.ComponentId = 8;

            Mocker.GetMock<IGameComponentRepository>()
                  .Setup(r => r.Find(8))
                  .Returns(new GameComponent { Id = 8, ComponentType = GameComponentType.Dlc, Key = "import:Beach Pack.nsp", Title = "Beach Pack.nsp" });

            Subject.BuildFileName(_game, _gameFile).Should().Be(Path.Combine("DLC", "Beach Pack"));
        }

        [Test]
        public void rename_should_leave_a_base_file_alone_even_with_a_stale_component_row()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";
            _namingConfig.DlcFileFormat = "{DLC Title}";
            _gameFile.ComponentId = 3;

            Mocker.GetMock<IGameComponentRepository>()
                  .Setup(r => r.Find(3))
                  .Returns(new GameComponent { Id = 3, ComponentType = GameComponentType.Base, Key = "base", Title = "Kirby" });

            Subject.BuildFileName(_game, _gameFile).Should().Be("Kirby (2022)");
        }

        // The import path: nothing is linked yet, so the release says what it is.

        [Test]
        public void import_should_name_an_update_release_from_its_parsed_version()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";

            var localGame = new LocalGame
            {
                Game = _game,
                Path = "/downloads/Kirby.Update.v1.5-GRP/Kirby.nsp",
                Quality = new QualityModel(Quality.UpdateOnly),
                FileGameInfo = new ParsedGameInfo { GameVersion = new GameVersion(1, 5) }
            };

            Subject.BuildImportFileName(_game, _gameFile, localGame, new List<CustomFormat>())
                .Should().Be(Path.Combine("Updates", "Kirby - v1.5"));
        }

        [Test]
        public void import_should_name_a_dlc_release_after_the_matching_metadata_slot()
        {
            _namingConfig.DlcFileFormat = "{DLC Title}";
            _game.Id = 11;

            Mocker.GetMock<IGameComponentRepository>()
                  .Setup(r => r.GetByGame(11))
                  .Returns(new List<GameComponent>
                  {
                      new GameComponent { ComponentType = GameComponentType.Dlc, Key = "igdb:5", Title = "Kirby: Beach Pack" }
                  });

            var localGame = new LocalGame
            {
                Game = _game,
                Path = "/downloads/Kirby.Beach.Pack.DLC-GRP/Kirby.Beach.Pack.nsp",
                Quality = new QualityModel(Quality.Retail),
                FileGameInfo = new ParsedGameInfo { ContentType = ReleaseContentType.DlcOnly }
            };

            Subject.BuildImportFileName(_game, _gameFile, localGame, new List<CustomFormat>())
                .Should().Be(Path.Combine("DLC", "Kirby - Beach Pack"));
        }

        [Test]
        public void import_should_name_a_non_component_release_with_the_standard_format()
        {
            _namingConfig.UpdateFileFormat = "{Game Title} - {Update Version}";
            _namingConfig.DlcFileFormat = "{DLC Title}";

            var localGame = new LocalGame
            {
                Game = _game,
                Path = "/downloads/Kirby.nsp",
                Quality = new QualityModel(Quality.Retail),
                FileGameInfo = new ParsedGameInfo { ContentType = ReleaseContentType.BaseGame }
            };

            Subject.BuildImportFileName(_game, _gameFile, localGame, new List<CustomFormat>())
                .Should().Be("Kirby (2022)");
        }
    }
}
