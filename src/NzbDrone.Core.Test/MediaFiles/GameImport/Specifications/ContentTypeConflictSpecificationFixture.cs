using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class ContentTypeConflictSpecificationFixture : CoreTest<ContentTypeConflictSpecification>
    {
        private static LocalGame Make(string file, ReleaseContentType folderType)
        {
            return new LocalGame
            {
                Path = (@"C:\Test\Downloads\" + file).AsOsAgnostic(),
                FileGameInfo = new ParsedGameInfo(),
                FolderGameInfo = new ParsedGameInfo { ContentType = folderType }
            };
        }

        [Test]
        public void should_reject_a_base_title_id_grabbed_as_dlc()
        {
            var decision = Subject.IsSatisfiedBy(Make("Monster Hunter Rise [0100B04011742000][v0].nsp", ReleaseContentType.DlcOnly), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.ContentTypeConflict);
        }

        [Test]
        public void should_accept_a_dlc_title_id_grabbed_as_dlc()
        {
            Subject.IsSatisfiedBy(Make("Monster Hunter Rise [0100B0401174308A][0].nsp", ReleaseContentType.DlcOnly), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_base_title_id_with_no_component_claim()
        {
            Subject.IsSatisfiedBy(Make("Monster Hunter Rise [0100B04011742000][v0].nsp", ReleaseContentType.Unknown), null).Accepted.Should().BeTrue();
        }
    }
}
