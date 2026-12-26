using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Games.Translations;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.RomCatalog;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.OrganizerTests.FileNameBuilderTests
{
    [TestFixture]
    public class FileNameBuilderFixture : CoreTest<FileNameBuilder>
    {
        private Game _game;
        private GameFile _gameFile;
        private List<GameTranslation> _gameTranslations;
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IComponentNameResolver>(Mocker.Resolve<ComponentNameResolver>());
            Mocker.SetConstant<IRomFileNameBuilder>(Mocker.Resolve<RomFileNameBuilder>());

            _gameTranslations = new List<GameTranslation>
            {
                new GameTranslation
                {
                    Language = Language.German,
                    Title = "German South Park"
                },

                new GameTranslation
                {
                    Language = Language.French,
                    Title = "French South Park"
                }
            };

            _game = Builder<Game>
                    .CreateNew()
                    .With(s => s.Title = "South Park")
                    .With(s => s.GameMetadata.Value.OriginalTitle = "South of the Park")
                    .Build();

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameGames = true;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);

            _gameFile = new GameFile { Quality = new QualityModel(Quality.Uplay), ReleaseGroup = "GamarrTest" };

            Mocker.GetMock<IQualityDefinitionService>()
                .Setup(v => v.Get(Moq.It.IsAny<Quality>()))
                .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));

            Mocker.GetMock<ICustomFormatService>()
                .Setup(v => v.All())
                .Returns(new List<CustomFormat>());

            Mocker.GetMock<IGameTranslationService>()
                .Setup(v => v.GetAllTranslationsForGameMetadata(It.IsAny<int>()))
                .Returns(_gameTranslations);
        }

        private void GivenProper()
        {
            _gameFile.Quality.Revision.Version = 2;
        }

        private void GivenReal()
        {
            _gameFile.Quality.Revision.Real = 1;
        }

        [Test]
        public void should_replace_Game_space_Title()
        {
            _namingConfig.StandardGameFormat = "{Game Title}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park");
        }

        [Test]
        public void should_replace_Game_underscore_Title()
        {
            _namingConfig.StandardGameFormat = "{Game_Title}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South_Park");
        }

        [Test]
        public void should_replace_Game_dot_Title()
        {
            _namingConfig.StandardGameFormat = "{Game.Title}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South.Park");
        }

        [Test]
        public void should_replace_Game_dash_Title()
        {
            _namingConfig.StandardGameFormat = "{Game-Title}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South-Park");
        }

        [Test]
        public void should_replace_GAME_TITLE_with_all_caps()
        {
            _namingConfig.StandardGameFormat = "{GAME TITLE}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("SOUTH PARK");
        }

        [Test]
        public void should_replace_GAME_TITLE_with_random_casing_should_keep_original_casing()
        {
            _namingConfig.StandardGameFormat = "{GaMe-TiTlE}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(_game.Title.Replace(' ', '-'));
        }

        [Test]
        public void should_replace_game_title_with_all_lower_case()
        {
            _namingConfig.StandardGameFormat = "{game title}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("south park");
        }

        [Test]
        public void should_replace_translated_game_title()
        {
            _namingConfig.StandardGameFormat = "{Game Title:FR}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("French South Park");
        }

        [Test]
        public void should_replace_translated_game_title_with_base_title_if_invalid_code()
        {
            _namingConfig.StandardGameFormat = "{Game Title:JP}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park");
        }

        [Test]
        public void should_replace_translated_game_title_with_base_title_if_no_translation_exists()
        {
            _namingConfig.StandardGameFormat = "{Game Title:JA}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park");
        }

        [Test]
        public void should_use_nointro_catalog_filename_when_nointro_profile_is_selected()
        {
            _namingConfig.RenameProfile = RenameProfile.NoIntroPreserveById;
            _gameFile.ComponentId = 50;
            _gameFile.RelativePath = "Mario Kart DS (2005) Unknown - Gamarr.nds";
            _gameFile.OriginalFilePath = "Nintendo - Nintendo DS/Mario Kart DS (Europe) (En,Fr,De,Es,It).nds";

            Mocker.GetMock<IGameComponentRepository>()
                .Setup(x => x.Get(50))
                .Returns(new GameComponent
                {
                    Id = 50,
                    Key = "nointro:retail:mario-kart-ds-europe-en-fr-de-es-it",
                    Title = "Mario Kart DS (Europe) (En,Fr,De,Es,It)"
                });

            Mocker.GetMock<INoIntroCatalogEntryRepository>()
                .Setup(x => x.All())
                .Returns(new[]
                {
                    new NoIntroCatalogEntry
                    {
                        SystemKey = "nintendo---nintendo-ds",
                        CanonicalName = "Mario Kart DS (Europe) (En,Fr,De,Es,It)",
                        CanonicalFileName = "Mario Kart DS (Europe) (En,Fr,De,Es,It).nds",
                        ReleaseNumber = "0201",
                        NumberedCanonicalFileName = "0201 - Mario Kart DS (Europe) (En,Fr,De,Es,It).nds"
                    }
                });

            Subject.BuildFileName(_game, _gameFile)
                .Should().Be("0201 - Mario Kart DS (Europe) (En,Fr,De,Es,It)");
        }

        [Test]
        public void should_replace_translated_game_title_with_fallback_if_no_translation_exists()
        {
            _namingConfig.StandardGameFormat = "{Game Title:JP|FR}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("French South Park");
        }

        [Test]
        public void should_replace_translated_game_title_with_original_if_no_translation_or_fallback_exists()
        {
            _namingConfig.StandardGameFormat = "{Game Title:JP|CN}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park");
        }

        [Test]
        public void should_cleanup_Game_Title()
        {
            _namingConfig.StandardGameFormat = "{Game.CleanTitle}";
            _game.Title = "South Park (1997)";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South.Park.1997");
        }

        [Test]
        public void should_replace_game_original_title()
        {
            _namingConfig.StandardGameFormat = "{Game OriginalTitle}";
            _game.GameMetadata.Value.OriginalTitle = "South of the Park";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South of the Park");
        }

        [Test]
        public void should_replace_game_certification()
        {
            _namingConfig.StandardGameFormat = "{Game Certification}";
            _game.GameMetadata.Value.Certification = "R";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("R");
        }

        [Test]
        public void should_replace_game_collection()
        {
            _namingConfig.StandardGameFormat = "{Game Collection}";
            _game.GameMetadata.Value.CollectionTitle = "South Part Collection";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Part Collection");
        }

        [Test]
        public void should_be_empty_for_null_collection()
        {
            _namingConfig.StandardGameFormat = "{Game Collection}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().BeEmpty();
        }

        [Test]
        public void should_replace_quality_title()
        {
            _namingConfig.StandardGameFormat = "{Quality Title}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("Uplay");
        }

        [Test]
        public void should_replace_quality_proper_with_proper()
        {
            _namingConfig.StandardGameFormat = "{Quality Proper}";
            GivenProper();

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("Proper");
        }

        [Test]
        public void should_replace_quality_real_with_real()
        {
            _namingConfig.StandardGameFormat = "{Quality Real}";
            GivenReal();

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("REAL");
        }

        [Test]
        public void should_replace_all_contents_in_pattern()
        {
            _namingConfig.StandardGameFormat = "{Game Title} [{Quality Title}]";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park [Uplay]");
        }

        [Test]
        public void use_file_name_when_sceneName_is_null()
        {
            _namingConfig.RenameGames = false;
            _gameFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(Path.GetFileNameWithoutExtension(_gameFile.RelativePath));
        }

        [Test]
        public void use_path_when_sceneName_and_relative_path_are_null()
        {
            _namingConfig.RenameGames = false;
            _gameFile.RelativePath = null;
            _gameFile.Path = @"C:\Test\Unsorted\Game - S01E01 - Test".AsOsAgnostic();

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(Path.GetFileNameWithoutExtension(_gameFile.Path));
        }

        [Test]
        public void use_file_name_when_sceneName_is_not_null()
        {
            _namingConfig.RenameGames = false;
            _gameFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _gameFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("30.Rock.S01E01.xvid-LOL");
        }

        [Test]
        public void should_replace_illegal_characters_when_renaming_is_disabled()
        {
            _namingConfig.RenameGames = false;
            _namingConfig.ReplaceIllegalCharacters = true;
            _namingConfig.ColonReplacementFormat = ColonReplacementFormat.Smart;

            _gameFile.SceneName = "30.Rock.S01E01.xvid:LOL";
            _gameFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(_game, _gameFile)
                .Should().Be("30.Rock.S01E01.xvid-LOL");
        }

        [Test]
        public void should_should_replace_release_group()
        {
            _namingConfig.StandardGameFormat = "{Release Group}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(_gameFile.ReleaseGroup);
        }

        [Test]
        public void should_be_able_to_use_original_title()
        {
            _game.Title = "30 Rock";
            _namingConfig.StandardGameFormat = "{Game Title} - {Original Title}";

            _gameFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _gameFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("30 Rock - 30.Rock.S01E01.xvid-LOL");
        }

        // TODO: Update this test or fix the underlying issue!
        /*
        [Test]
        public void should_replace_double_period_with_single_period()
        {
            _namingConfig.StandardGameFormat = "{Game.Title}.";

            Subject.BuildFileName(new Game { Title = "Chicago P.D." }, _gameFile)
                   .Should().Be("Chicago.P.D.");
        }

        [Test]
        public void should_replace_triple_period_with_single_period()
        {
            _namingConfig.StandardGameFormat = "{Game.Title}";

            Subject.BuildFileName( new Game { Title = "Chicago P.D.." }, _gameFile)
                   .Should().Be("Chicago.P.D.S06E06.Part.1");
        }*/

        [Test]
        public void should_include_affixes_if_value_not_empty()
        {
            _namingConfig.StandardGameFormat = "{Game.Title}.{_Quality.Title_}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South.Park._Uplay");
        }

        [Test]
        public void should_return_empty_for_mediainfo_full()
        {
            _namingConfig.StandardGameFormat = "{Game.Title}.{MEDIAINFO.FULL}";

            _gameFile.MediaInfo = new MediaInfoModel()
            {
                VideoFormat = "h264",
                AudioFormat = "dts",
                AudioLanguages = new List<string> { "eng", "spa" },
                Subtitles = new List<string> { "eng", "spa", "ita" }
            };

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South.Park");
        }

        [Test]
        public void should_return_empty_for_mediainfo_3d_and_simple()
        {
            _namingConfig.StandardGameFormat = "{Game.Title}.{MEDIAINFO.3D}.{MediaInfo.Simple}";

            _gameFile.MediaInfo = new MediaInfoModel()
            {
                VideoFormat = "h264",
                VideoMultiViewCount = 2,
                AudioFormat = "dts",
                AudioLanguages = new List<string> { "eng" },
                Subtitles = new List<string> { "eng", "spa", "ita" }
            };

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South.Park");
        }

        [Test]
        public void should_remove_duplicate_non_word_characters()
        {
            _game.Title = "Venture Bros.";
            _namingConfig.StandardGameFormat = "{Game.Title}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("Venture.Bros");
        }

        [Test]
        public void should_use_existing_filename_when_scene_name_is_not_available()
        {
            _namingConfig.RenameGames = true;
            _namingConfig.StandardGameFormat = "{Original Title}";

            _gameFile.SceneName = null;
            _gameFile.RelativePath = "existing.file.mkv";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(Path.GetFileNameWithoutExtension(_gameFile.RelativePath));
        }

        [Test]
        public void should_be_able_to_use_only_original_title()
        {
            _game.Title = "30 Rock";
            _namingConfig.StandardGameFormat = "{Original Title}";

            _gameFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _gameFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("30.Rock.S01E01.xvid-LOL");
        }

        [Test]
        public void should_not_include_quality_proper_when_release_is_not_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Quality Title} {Quality Proper}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("Uplay");
        }

        [Test]
        public void should_wrap_proper_in_square_brackets()
        {
            _namingConfig.StandardGameFormat = "{Game Title} [{Quality Title}] {[Quality Proper]}";

            GivenProper();

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park [Uplay] [Proper]");
        }

        [Test]
        public void should_not_wrap_proper_in_square_brackets_when_not_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Game Title} [{Quality Title}] {[Quality Proper]}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park [Uplay]");
        }

        [Test]
        public void should_replace_quality_full_with_quality_title_only_when_not_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Game Title} [{Quality Full}]";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park [Uplay]");
        }

        [Test]
        public void should_replace_quality_full_with_quality_title_and_proper_only_when_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Game Title} [{Quality Full}]";

            GivenProper();

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park [Uplay Proper]");
        }

        [Test]
        public void should_replace_quality_full_with_quality_title_and_real_when_a_real()
        {
            _namingConfig.StandardGameFormat = "{Game Title} [{Quality Full}]";
            GivenReal();

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park [Uplay REAL]");
        }

        [TestCase(' ')]
        [TestCase('-')]
        [TestCase('.')]
        [TestCase('_')]
        public void should_trim_extra_separators_from_end_when_quality_proper_is_not_included(char separator)
        {
            _namingConfig.StandardGameFormat = string.Format("{{Quality{0}Title}}{0}{{Quality{0}Proper}}", separator);

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("Uplay");
        }

        [TestCase(' ')]
        [TestCase('-')]
        [TestCase('.')]
        [TestCase('_')]
        public void should_trim_extra_separators_from_middle_when_quality_proper_is_not_included(char separator)
        {
            _namingConfig.StandardGameFormat = string.Format("{{Quality{0}Title}}{0}{{Quality{0}Proper}}{0}{{Game{0}Title}}", separator);

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(string.Format("Uplay{0}South{0}Park", separator));
        }

        [TestCase("en-US")]
        [TestCase("fr-FR")]
        [TestCase("az")]
        [TestCase("tr-TR")]
        public void should_replace_all_tokens_for_different_cultures(string culture)
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);

            _game.IgdbId = 124578;
            _game.Year = 2020;
            GivenMediaInfoModel();

            _namingConfig.StandardGameFormat = "{Game CleanTitle} ({Release Year}) [{Quality Title}] [igdb-{IgdbId}]";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("South Park (2020) [Uplay] [igdb-124578]");
        }

        [Test]
        public void should_be_able_to_use_original_filename_only()
        {
            _game.Title = "30 Rock";
            _namingConfig.StandardGameFormat = "{Original Filename}";

            _gameFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _gameFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("30 Rock - S01E01 - Test");
        }

        [Test]
        public void should_use_Gamarr_as_release_group_when_not_available()
        {
            _gameFile.ReleaseGroup = null;
            _namingConfig.StandardGameFormat = "{Release Group}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("Gamarr");
        }

        [TestCase("{Game Title}{-Release Group}", "South Park")]
        [TestCase("{Game Title}{ Release Group}", "South Park")]
        [TestCase("{Game Title}{ [Release Group]}", "South Park")]
        public void should_not_use_Gamarr_as_release_group_if_pattern_has_separator(string pattern, string expectedFileName)
        {
            _gameFile.ReleaseGroup = null;
            _namingConfig.StandardGameFormat = pattern;

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(expectedFileName);
        }

        [TestCase("0SEC")]
        [TestCase("2HD")]
        [TestCase("IMMERSE")]
        public void should_use_existing_casing_for_release_group(string releaseGroup)
        {
            _gameFile.ReleaseGroup = releaseGroup;
            _namingConfig.StandardGameFormat = "{Release Group}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be(releaseGroup);
        }

        [Test]
        public void should_return_empty_for_audio_languages()
        {
            _gameFile.ReleaseGroup = null;

            GivenMediaInfoModel(audioLanguages: "eng/deu");

            _namingConfig.StandardGameFormat = "{MediaInfo AudioLanguages}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().BeEmpty();
        }

        [Test]
        public void should_return_empty_for_audio_languages_all()
        {
            _gameFile.ReleaseGroup = null;

            GivenMediaInfoModel(audioLanguages: "eng/deu");

            _namingConfig.StandardGameFormat = "{MediaInfo AudioLanguagesAll}";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().BeEmpty();
        }

        [Test]
        public void should_return_empty_for_subtitle_languages()
        {
            _gameFile.ReleaseGroup = null;

            GivenMediaInfoModel(subtitles: "eng/deu");

            _namingConfig.StandardGameFormat = "{MediaInfo SubtitleLanguages}End";

            Subject.BuildFileName(_game, _gameFile)
                   .Should().Be("End");
        }

        [TestCase(HdrFormat.None)]
        [TestCase(HdrFormat.Hlg10)]
        [TestCase(HdrFormat.Hdr10)]
        public void should_return_empty_for_mediainfo_videodynamicrange(HdrFormat hdrFormat)
        {
            _namingConfig.StandardGameFormat =
                "{Game.Title}.{MediaInfo VideoDynamicRange}";

            GivenMediaInfoModel(hdrFormat: hdrFormat);

            Subject.BuildFileName(_game, _gameFile)
                .Should().Be("South.Park");
        }

        private void GivenMediaInfoModel(string videoCodec = "h264",
            string audioCodec = "dts",
            int audioChannels = 6,
            int videoBitDepth = 8,
            HdrFormat hdrFormat = HdrFormat.None,
            string audioLanguages = "eng",
            string subtitles = "eng/spa/ita",
            int schemaRevision = 5)
        {
            _gameFile.MediaInfo = new MediaInfoModel
            {
                VideoFormat = videoCodec,
                AudioFormat = audioCodec,
                AudioChannels = audioChannels,
                AudioLanguages = audioLanguages.Split("/").ToList(),
                Subtitles = subtitles.Split("/").ToList(),
                VideoBitDepth = videoBitDepth,
                VideoHdrFormat = hdrFormat,
                SchemaRevision = schemaRevision
            };
        }
    }
}
