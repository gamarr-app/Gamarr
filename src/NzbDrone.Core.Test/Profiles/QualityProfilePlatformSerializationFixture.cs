using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Games;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Profiles
{
    [TestFixture]
    public class QualityProfilePlatformSerializationFixture : CoreTest
    {
        // The platform picker in the quality profile modal
        // (frontend/src/Settings/Profiles/Quality/platformOptions.ts) keys its
        // options by these wire names. If they drift, saved platforms stop
        // matching an option and the selection looks like it was never saved.
        [TestCase(PlatformFamily.PC, "pc")]
        [TestCase(PlatformFamily.Linux, "linux")]
        [TestCase(PlatformFamily.Mac, "mac")]
        [TestCase(PlatformFamily.PlayStation, "playStation")]
        [TestCase(PlatformFamily.SonyPS5, "sonyPS5")]
        [TestCase(PlatformFamily.SonyPS4, "sonyPS4")]
        [TestCase(PlatformFamily.SonyPS3, "sonyPS3")]
        [TestCase(PlatformFamily.SonyPSP, "sonyPSP")]
        [TestCase(PlatformFamily.SonyPSVita, "sonyPSVita")]
        [TestCase(PlatformFamily.Xbox, "xbox")]
        [TestCase(PlatformFamily.Nintendo, "nintendo")]
        [TestCase(PlatformFamily.NintendoSwitch, "nintendoSwitch")]
        [TestCase(PlatformFamily.NintendoSwitch2, "nintendoSwitch2")]
        [TestCase(PlatformFamily.NintendoWiiU, "nintendoWiiU")]
        [TestCase(PlatformFamily.NintendoWii, "nintendoWii")]
        [TestCase(PlatformFamily.Nintendo3DS, "nintendo3DS")]
        [TestCase(PlatformFamily.NintendoDSi, "nintendoDSi")]
        [TestCase(PlatformFamily.NintendoDS, "nintendoDS")]
        [TestCase(PlatformFamily.NintendoGBA, "nintendoGBA")]
        [TestCase(PlatformFamily.NintendoGBC, "nintendoGBC")]
        [TestCase(PlatformFamily.NintendoGB, "nintendoGB")]
        [TestCase(PlatformFamily.NintendoNES, "nintendoNES")]
        [TestCase(PlatformFamily.NintendoSNES, "nintendoSNES")]
        [TestCase(PlatformFamily.NintendoN64, "nintendoN64")]
        [TestCase(PlatformFamily.NintendoFDS, "nintendoFDS")]
        [TestCase(PlatformFamily.NintendoVirtualBoy, "nintendoVirtualBoy")]
        [TestCase(PlatformFamily.NintendoPokemonMini, "nintendoPokemonMini")]
        public void should_serialize_platform_as_camel_case_name_and_read_it_back(PlatformFamily platform, string wireName)
        {
            var json = STJson.ToJson(new List<PlatformFamily> { platform });

            json.Should().Contain($"\"{wireName}\"");

            STJson.Deserialize<List<PlatformFamily>>(json).Should().Equal(platform);
        }
    }
}
