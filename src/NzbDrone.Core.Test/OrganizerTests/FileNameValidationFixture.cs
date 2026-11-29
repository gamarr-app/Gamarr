using FluentAssertions;
using FluentValidation;
using NUnit.Framework;
using NzbDrone.Core.Organizer;

namespace NzbDrone.Core.Test.OrganizerTests
{
    [TestFixture]
    public class FileNameValidationFixture
    {
        private class Holder
        {
            public string GameFormat { get; set; }
            public string FolderFormat { get; set; }
            public string UpdateFormat { get; set; }
            public string DlcFormat { get; set; }
        }

        private class HolderValidator : AbstractValidator<Holder>
        {
            public HolderValidator()
            {
                RuleFor(c => c.GameFormat).ValidGameFormat();
                RuleFor(c => c.FolderFormat).ValidGameFolderFormat();
                RuleFor(c => c.UpdateFormat).ValidUpdateFileFormat();
                RuleFor(c => c.DlcFormat).ValidDlcFileFormat();
            }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        public void blank_formats_report_only_the_not_empty_error(string value)
        {
            var result = new HolderValidator().Validate(new Holder { GameFormat = value, FolderFormat = value });

            // One NotEmpty error per property, nothing from the other rules, and no throw.
            result.Errors.Should().HaveCount(2);
        }

        [Test]
        public void valid_formats_pass()
        {
            var result = new HolderValidator().Validate(new Holder
            {
                GameFormat = "{Game Title} ({Release Year})",
                FolderFormat = "{Game Title}"
            });

            result.IsValid.Should().BeTrue();
        }

        private static Holder Valid(string update = null, string dlc = null)
        {
            return new Holder
            {
                GameFormat = "{Game Title} ({Release Year})",
                FolderFormat = "{Game Title}",
                UpdateFormat = update,
                DlcFormat = dlc
            };
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        public void blank_component_formats_are_valid(string value)
        {
            new HolderValidator().Validate(Valid(value, value)).IsValid.Should().BeTrue();
        }

        [TestCase("{Game Title} - {Update Version}")]
        [TestCase("Updates/{Game Title} {[Update Version]}")]
        [TestCase("{Update version:5}")]
        [TestCase("{Original Filename}")]
        public void valid_update_formats_pass(string value)
        {
            new HolderValidator().Validate(Valid(update: value)).IsValid.Should().BeTrue();
        }

        [TestCase("{Game Title} ({Release Year})")]
        [TestCase("{DLC Title}")]
        public void update_format_without_a_version_is_rejected(string value)
        {
            new HolderValidator().Validate(Valid(update: value)).Errors.Should().ContainSingle()
                .Which.PropertyName.Should().Be("UpdateFormat");
        }

        [TestCase("{DLC Title}")]
        [TestCase("DLC/{Game Title} - {[DLC CleanTitle]}")]
        [TestCase("{DLC Title:30}")]
        [TestCase("{Original Title}")]
        public void valid_dlc_formats_pass(string value)
        {
            new HolderValidator().Validate(Valid(dlc: value)).IsValid.Should().BeTrue();
        }

        [TestCase("{Game Title} ({Release Year})")]
        [TestCase("{Update Version}")]
        public void dlc_format_without_a_title_is_rejected(string value)
        {
            new HolderValidator().Validate(Valid(dlc: value)).Errors.Should().ContainSingle()
                .Which.PropertyName.Should().Be("DlcFormat");
        }

        [TestCase("../{DLC Title}")]
        [TestCase("DLC/../../{DLC Title}")]
        [TestCase("C:\\{DLC Title}")]
        public void component_formats_must_stay_inside_the_game_folder(string value)
        {
            new HolderValidator().Validate(Valid(dlc: value)).IsValid.Should().BeFalse();
        }
    }
}
