using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games.Components;
using NzbDrone.Core.RomCatalog;

namespace NzbDrone.Core.Test.RomCatalog
{
    [TestFixture]
    public class NoIntroComponentMatcherFixture
    {
        private static NoIntroCatalogEntry Entry(string canonicalName, string parentCanonicalName = null)
        {
            return new NoIntroCatalogEntry
            {
                CanonicalName = canonicalName,
                ParentCanonicalName = parentCanonicalName
            };
        }

        private static GameComponent Component(GameComponentType type, string key, string title)
        {
            return new GameComponent
            {
                ComponentType = type,
                Key = key,
                Title = title
            };
        }

        [Test]
        public void should_match_a_nointro_slot_by_the_slug_of_its_entry()
        {
            var component = Component(GameComponentType.NoIntroRetailRom, "nointro:retail:mario-kart-ds-europe", "Something Else");

            NoIntroComponentMatcher.IsComponentMatch(component, Entry("Mario Kart DS (Europe)")).Should().BeTrue();
        }

        [Test]
        public void should_match_a_nointro_slot_by_title_when_its_key_does_not_match()
        {
            var component = Component(GameComponentType.NoIntroRetailRom, "nointro:retail:other", "Mario Kart DS (Europe)");

            NoIntroComponentMatcher.IsComponentMatch(component, Entry("Mario Kart DS (Europe)")).Should().BeTrue();
            NoIntroComponentMatcher.IsComponentMatch(component, Entry("Mario Kart DS (Europe) (Rev 1)")).Should().BeTrue();
        }

        [Test]
        public void should_match_a_clone_of_the_slot_title()
        {
            var component = Component(GameComponentType.Base, "base", "Mario Kart DS");

            NoIntroComponentMatcher.IsComponentMatch(component, Entry("Mario Kart DS (Japan)", "Mario Kart DS")).Should().BeTrue();
        }

        [Test]
        public void should_not_match_a_different_title_that_only_shares_a_prefix()
        {
            var component = Component(GameComponentType.Base, "base", "Mario Kart");

            NoIntroComponentMatcher.IsComponentMatch(component, Entry("Mario Kart DS (Europe)")).Should().BeFalse();
        }

        [Test]
        public void should_not_match_an_entry_without_a_name_or_a_missing_component()
        {
            NoIntroComponentMatcher.IsComponentMatch(Component(GameComponentType.Base, "base", "Mario Kart"), Entry(null)).Should().BeFalse();
            NoIntroComponentMatcher.IsComponentMatch(null, Entry("Mario Kart DS (Europe)")).Should().BeFalse();
        }

        [TestCase(GameComponentType.NoIntroRetailRom, true)]
        [TestCase(GameComponentType.NoIntroMultiboot, true)]
        [TestCase(GameComponentType.NoIntroVideo, true)]
        [TestCase(GameComponentType.NoIntroBios, true)]
        [TestCase(GameComponentType.NoIntroRomhackOrUnverified, true)]
        [TestCase(GameComponentType.Base, false)]
        [TestCase(GameComponentType.Update, false)]
        [TestCase(GameComponentType.Dlc, false)]
        public void should_identify_nointro_components(GameComponentType type, bool expected)
        {
            NoIntroComponentMatcher.IsNoIntroComponent(Component(type, "key", "Title")).Should().Be(expected);
        }
    }
}
