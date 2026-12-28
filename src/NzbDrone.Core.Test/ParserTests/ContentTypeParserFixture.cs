using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class ContentTypeParserFixture : CoreTest
    {
        // Reporter's files (#275): the name says nothing, the Switch title id does
        [TestCase("Monster Hunter Rise Sunbreak Deluxe Kit [0100B0401174308A][0].nsp", ReleaseContentType.DlcOnly)]
        [TestCase("Xenoblade Chronicles 3 [Wave 4][010074F013263004][v0][US]", ReleaseContentType.DlcOnly)]
        [TestCase("Xenoblade Chronicles 3 [010074F013262800][v196608]", ReleaseContentType.UpdateOnly)]
        [TestCase("Monster Hunter Rise [0100B04011742000][v0].nsp", ReleaseContentType.Unknown)]
        [TestCase("Monster Hunter Rise.nsp", ReleaseContentType.Unknown)]
        public void should_classify_by_switch_title_id(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        // The id's kind (base, update, add-on) is derived from the base id, which only
        // holds for Switch 1 (01) ids. A native Switch 2 (04) id names a platform and
        // no kind: these real ids are plainly an edition, not an update or DLC by
        // the Switch 1 rule.
        [TestCase("Overcooked  2  Switch 2 Edition [04006FD0080B2001] [1 0 19]")]
        [TestCase("Persona 3 Reload [040091c0232ee000][v262144]")]
        [TestCase("The Legend of Zelda Tears of the Kingdom  Switch 2 Edition [0400F2C0115B6001] [v1 4 3]")]
        public void should_not_read_a_kind_off_a_switch_2_title_id(string title)
        {
            QualityParser.ParseSwitchTitleIdKind(title).Should().Be(ReleaseContentType.Unknown);
            ContentTypeParser.ParseContentType(title).Should().Be(ReleaseContentType.Unknown);
        }

        // "Game [NSP + Update 1.0.1]" is a full game with its update in the box, and
        // read as an update-only release it would never import over its base. Real
        // names from the sweep of the Switch releases on the indexers (#222).
        [TestCase("Luigi's Mansion 3 [NSP + XCI + NSZ + Update 1.2.0]")]
        [TestCase("Super Mario Maker 2 [NSP + XCI + Update 3.0.0]")]
        [TestCase("Resident Evil 4 {NSP + Update 1.0.1]")]
        [TestCase("Xenoblade Chronicles 2 [USA][NSP + XCI + DLCs + Update 2.0.2]")]
        [TestCase("The Legend of Heroes Trails of Cold Steel III [NSP + Update + DLC]")]
        [TestCase("Super Mario Party Jamboree + Update [SWITCH]")]
        [TestCase("[SWITCH] Pokken Tournament DX + Update [1.3.3] + DLC [XCI] [AIO]")]
        [TestCase("Donkey Kong Bananza Switch 2 Dump (1.0.0 + update 3.2.0 + dlc 1.0.0)")]
        [TestCase("Dead Space [build 10602756 + DLC] (2023) PC | RePack от Decepticon | Digital Deluxe Edition")]
        public void should_read_a_bundle_of_game_and_add_ons_as_the_game(string title)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(ReleaseContentType.Unknown);
            QualityParser.ParseQuality(title).Quality.Should().NotBe(Quality.UpdateOnly);
        }

        // ...while an update or DLC that is not listed after a game still is one.
        [TestCase("Splatoon 3 Update 9.3.0 (NSP)", ReleaseContentType.UpdateOnly)]
        [TestCase("Super Mario Party Jamboree Update 1.1.0 [NSP]", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Name.Update.Only-CODEX", ReleaseContentType.UpdateOnly)]
        [TestCase("Fate/Samurai Remnant - DLC [NSZ]", ReleaseContentType.DlcOnly)]
        public void should_still_read_an_add_on_that_is_not_a_bundled_list_as_one(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        // A port note says where the game came from, so the DLC or update it lists is
        // part of the port and not what this release is.
        [TestCase("Dishonored (homebrew port   DLC) for Nintendo Switch [NSP]")]
        [TestCase("Dishonored (homebrew port + DLC) for Nintendo Switch [NSP]")]
        [TestCase("Fear and Hunger (homebrew port + Update 1.2) for Nintendo Switch [NSP]")]
        public void should_not_read_the_content_type_off_a_port_note(string title)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(ReleaseContentType.Unknown);
            QualityParser.ParseQuality(title).Quality.Should().NotBe(Quality.UpdateOnly);
        }

        [Test]
        public void should_still_read_a_dlc_marker_outside_a_port_note()
        {
            ContentTypeParser.ParseContentType("Dishonored DLC (homebrew port) for Nintendo Switch [NSP]").Should().Be(ReleaseContentType.DlcOnly);
        }

        [Test]
        public void should_report_a_base_title_id_as_base_game()
        {
            QualityParser.ParseSwitchTitleIdKind("Monster Hunter Rise [0100B04011742000][v0].nsp").Should().Be(ReleaseContentType.BaseGame);
        }

        [TestCase("Monster Hunter Rise: Sunbreak - Deluxe Kit (2021) [Switch / Multi-Language / USA / GameDOX] [DLC]", ReleaseContentType.DlcOnly)]
        [TestCase("Xenoblade Chronicles 3 - DLC Wave 4 (Future Redeemed) (2022) [Switch / Multi-Language / USA, Europe / GameDOX] [DLC]", ReleaseContentType.DlcOnly)]
        [TestCase("Game.Name.DLC.Only-CODEX", ReleaseContentType.DlcOnly)]
        [TestCase("Game.Name.DLC-PLAZA", ReleaseContentType.DlcOnly)]
        [TestCase("Game.Name.Addon.Only-SKIDROW", ReleaseContentType.DlcOnly)]
        public void should_detect_dlc_only_releases(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        [TestCase("Game.Name.Update.Only-CODEX", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Name.Patch.Only-PLAZA", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Name.Update.5.Only-SKIDROW", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Name.Hotfix.Only-RELOADED", ReleaseContentType.UpdateOnly)]
        public void should_detect_update_only_releases(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        // Real scene update names (srrdb corpus) carry a version, not "only"
        [TestCase("Wreckreation.Update.v1.7.0.153795-RUNE", ReleaseContentType.UpdateOnly)]
        [TestCase("The.Hundred.Line.Last.Defense.Academy.Update.v1.2.2-RUNE", ReleaseContentType.UpdateOnly)]
        [TestCase("Solo.Leveling.ARISE.OVERDRIVE.Update.v1.1.93-RUNE", ReleaseContentType.UpdateOnly)]
        [TestCase("7.Days.To.Die.Update.v2.5.b23.incl.DLC-RUNE", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Name.Patch.1.05-CODEX", ReleaseContentType.UpdateOnly)]
        [TestCase("Game.Name.Update.Build.14332-TENOKE", ReleaseContentType.UpdateOnly)]
        public void should_detect_versioned_update_releases(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        // Games whose titles contain update-ish words must not classify as updates
        [TestCase("Patch.Quest-TENOKE")]
        [TestCase("Update.Eight.Deluxe.Edition-RUNE")]
        public void should_not_classify_titles_containing_update_words_without_version(string title)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(ReleaseContentType.Unknown);
        }

        // Repacker bundles are full games even when the name carries an
        // update number — they must not classify as update-only
        [TestCase("FIFA 15 Ultimate Team Edition Update 8 2014 PC RePack от R.G. Механики")]
        [TestCase("God of War v1 0 1 Day 1 Patch Build 8008283 Bonus OST MULTi18 FitGirl Repack")]
        [TestCase("Final Fantasy XIII Update 3 2014 PC Steam-Rip от Let'sРlay")]
        public void should_not_classify_repacker_bundles_as_update_only(string title)
        {
            ContentTypeParser.ParseContentType(title).Should().NotBe(ReleaseContentType.UpdateOnly);
        }

        // But a scene REPACK tag on an update release is still an update
        [TestCase("Game.Name.Update.v1.7.REPACK-RUNE", ReleaseContentType.UpdateOnly)]
        public void should_keep_scene_repack_updates_as_update_only(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        [TestCase("Game.Name.Season.Pass-CODEX", ReleaseContentType.SeasonPass)]
        [TestCase("Game.Name.DLC.Bundle-PLAZA", ReleaseContentType.SeasonPass)]
        [TestCase("Game.Name.Expansion.Pass-SKIDROW", ReleaseContentType.SeasonPass)]
        [TestCase("Game.Name.Content.Pack-RELOADED", ReleaseContentType.SeasonPass)]
        public void should_detect_season_pass_releases(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        [TestCase("Game.Name.Expansion-CODEX", ReleaseContentType.Expansion)]
        [TestCase("Game.Name.Expansion.Pack-PLAZA", ReleaseContentType.Expansion)]
        [TestCase("Game.Name.Standalone.Expansion-SKIDROW", ReleaseContentType.Expansion)]
        public void should_detect_expansion_releases(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        // Kiosk/store demo builds (#207) - the reported shape is the first case
        [TestCase("Super.Mario.Odyssey.KIOSK.eShop.INTERNAL.NSW-VENOM", ReleaseContentType.Demo)]
        [TestCase("Super Mario Odyssey KIOSK eShop INTERNAL NSW-VENOM", ReleaseContentType.Demo)]
        [TestCase("Game.Name.Store.Demo-CODEX", ReleaseContentType.Demo)]
        [TestCase("Game.Name.Playable.Demo.NSW-VENOM", ReleaseContentType.Demo)]
        [TestCase("Game.Name.Demo-CODEX", ReleaseContentType.Demo)]
        [TestCase("Game.Name.DEMO.NSW-VENOM", ReleaseContentType.Demo)]
        [TestCase("Game.Name.Trial.Version-PLAZA", ReleaseContentType.Demo)]
        [TestCase("Game.Name.TRIAL-RUNE", ReleaseContentType.Demo)]
        [TestCase("Game.Name.Preview.Build-SKIDROW", ReleaseContentType.Demo)]
        [TestCase("Game.Name.PREVIEW-RELOADED", ReleaseContentType.Demo)]
        [TestCase("Game.Name.Tech.Demo-FLT", ReleaseContentType.Demo)]
        [TestCase("Game.Name.Shareware-CODEX", ReleaseContentType.Demo)]
        public void should_detect_demo_and_kiosk_builds(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        // A demo marker outranks the edition markers: a demo of a complete
        // edition is still a demo
        [TestCase("Ведьмак KIOSK", "Ведьмак")]
        [TestCase("Game Name KIOSK", "Game Name")]
        public void should_remove_demo_metadata_from_a_title_in_any_alphabet(string title, string expected)
        {
            ContentTypeParser.RemoveDemoBuildMetadata(title).Should().Be(expected);
        }

        [Test]
        public void demo_should_outrank_complete_edition()
        {
            ContentTypeParser.ParseContentType("Game.Name.Complete.Edition.KIOSK.NSW-VENOM").Should().Be(ReleaseContentType.Demo);
        }

        // Games whose titles contain a demo-ish word are not demos. The bare
        // words only count in the metadata tail, and KIOSK needs a leading
        // delimiter, so a title that opens with it is left alone.
        [TestCase("Demolition.Company.Gold.Edition-TENOKE")]
        [TestCase("Trials.of.Mana-CODEX")]
        [TestCase("Super.Demo.Derby.Racing.Challenge-PLAZA")]
        [TestCase("Demon.Slayer.The.Hinokami.Chronicles-RUNE")]
        [TestCase("Kiosk.Simulator-TENOKE")]
        [TestCase("Preview.Island.Adventure.v1.2-FLT")]
        public void should_not_classify_titles_containing_demo_words_as_demos(string title)
        {
            ContentTypeParser.ParseContentType(title).Should().NotBe(ReleaseContentType.Demo);
        }

        [TestCase("Game.Name.Complete.Edition-CODEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.GOTY-PLAZA", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.Game.of.the.Year-SKIDROW", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.Ultimate.Edition-RELOADED", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.Definitive.Edition-GOG", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.Gold.Edition-EMPRESS", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.Legendary.Edition-CODEX", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.Includes.All.DLC-PLAZA", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.With.All.DLCs-SKIDROW", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.All.DLCs.Included-RELOADED", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.Premium.Edition-GOG", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.MULTi10.Repack.All.DLC-FAKE", ReleaseContentType.BaseGameWithAllDlc)]
        [TestCase("Game.Name.v2.1.All.DLC-EMPRESS", ReleaseContentType.BaseGameWithAllDlc)]
        public void should_detect_complete_edition_releases(string title, ReleaseContentType expected)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(expected);
        }

        [Test]
        public void all_dlc_bundle_should_remain_season_pass()
        {
            ContentTypeParser.ParseContentType("Game.Name.All.DLC.Bundle-CODEX").Should().Be(ReleaseContentType.SeasonPass);
        }

        [TestCase("Game.Name-CODEX")]
        [TestCase("Game.Name.v1.5-PLAZA")]
        [TestCase("Game.Name.Repack-FitGirl")]
        [TestCase("Game.Name-GOG")]
        public void should_return_unknown_for_base_game_releases(string title)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(ReleaseContentType.Unknown);
        }

        [TestCase("")]
        [TestCase(null)]
        public void should_handle_null_and_empty_input(string title)
        {
            ContentTypeParser.ParseContentType(title).Should().Be(ReleaseContentType.Unknown);
        }

        [Test]
        public void release_content_type_should_indicate_requires_base_game()
        {
            ReleaseContentType.DlcOnly.RequiresBaseGame().Should().BeTrue();
            ReleaseContentType.UpdateOnly.RequiresBaseGame().Should().BeTrue();
            ReleaseContentType.SeasonPass.RequiresBaseGame().Should().BeTrue();
            ReleaseContentType.BaseGame.RequiresBaseGame().Should().BeFalse();
            ReleaseContentType.BaseGameWithAllDlc.RequiresBaseGame().Should().BeFalse();

            // An expansion is applied on top of a base game (#212)
            ReleaseContentType.Expansion.RequiresBaseGame().Should().BeTrue();
            ReleaseContentType.Unknown.RequiresBaseGame().Should().BeFalse();
        }

        [Test]
        public void release_content_type_should_indicate_includes_base_game()
        {
            ReleaseContentType.BaseGame.IncludesBaseGame().Should().BeTrue();
            ReleaseContentType.BaseGameWithAllDlc.IncludesBaseGame().Should().BeTrue();
            ReleaseContentType.Unknown.IncludesBaseGame().Should().BeTrue();
            ReleaseContentType.DlcOnly.IncludesBaseGame().Should().BeFalse();
            ReleaseContentType.UpdateOnly.IncludesBaseGame().Should().BeFalse();
            ReleaseContentType.SeasonPass.IncludesBaseGame().Should().BeFalse();
            ReleaseContentType.Expansion.IncludesBaseGame().Should().BeFalse();
        }

        [Test]
        public void release_content_type_should_indicate_includes_dlc()
        {
            ReleaseContentType.BaseGameWithAllDlc.IncludesDlc().Should().BeTrue();
            ReleaseContentType.DlcOnly.IncludesDlc().Should().BeTrue();
            ReleaseContentType.SeasonPass.IncludesDlc().Should().BeTrue();
            ReleaseContentType.Expansion.IncludesDlc().Should().BeTrue();
            ReleaseContentType.BaseGame.IncludesDlc().Should().BeFalse();
            ReleaseContentType.UpdateOnly.IncludesDlc().Should().BeFalse();
            ReleaseContentType.Unknown.IncludesDlc().Should().BeFalse();
        }
    }
}
