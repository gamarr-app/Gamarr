using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.RomCatalog;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.RomCatalog
{
    [TestFixture]
    public class NoIntroCatalogPersistenceFixture : DbTest
    {
        [Test]
        public void should_persist_generic_nointro_catalog_models_without_gamefile_semantics()
        {
            var sourceRepository = Mocker.Resolve<NoIntroCatalogSourceRepository>();
            var entryRepository = Mocker.Resolve<NoIntroCatalogEntryRepository>();
            var resultRepository = Mocker.Resolve<NoIntroVerificationResultRepository>();

            var source = sourceRepository.Insert(new NoIntroCatalogSource
            {
                Name = "No-Intro",
                SourceUrl = "https://example.invalid/nointro.dat",
                PinnedRevision = "rev-1",
                CatalogVersion = "2026-07-01"
            });

            var entry = entryRepository.Insert(new NoIntroCatalogEntry
            {
                CatalogSourceId = source.Id,
                SystemKey = "nintendo-gba",
                CanonicalName = "F-Zero for Game Boy Advance (Japan)",
                CanonicalFileName = "0001 - F-Zero for Game Boy Advance (Japan).zip"
            });

            var result = resultRepository.Insert(new NoIntroVerificationResult
            {
                GameFileId = 2,
                RelativePath = "0001 - F-Zero for Game Boy Advance (Japan).zip",
                Status = NoIntroVerificationStatus.Verified,
                Reason = NoIntroVerificationReason.None,
                ExpectedFileName = "0001 - F-Zero for Game Boy Advance (Japan).zip",
                CheckedAt = DateTime.UtcNow
            });

            source.Id.Should().BeGreaterThan(0);
            entry.Id.Should().BeGreaterThan(0);
            result.Id.Should().BeGreaterThan(0);
            resultRepository.Get(result.Id).GameFileId.Should().Be(2);
        }
    }
}
