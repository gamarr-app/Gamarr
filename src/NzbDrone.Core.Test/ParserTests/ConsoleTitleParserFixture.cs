using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    /// <summary>
    /// Every title below is a verbatim release name taken from
    /// GET /api/v3/release?gameId=60 (Kirby and the Forgotten Land) against the
    /// live instance - not a constructed example. Twelve of the eighteen used to
    /// come back "Unable to parse release", which happened before any platform
    /// or quality logic ran and so masked every other fix.
    ///
    /// Note the SPACE before the container in "... [v0] nsp": Prowlarr and
    /// TorrentDownload normalise the extension separator to whitespace, so a
    /// real grab never carries a literal dot there.
    /// </summary>
    [TestFixture]
    public class ConsoleTitleParserFixture : CoreTest
    {
        // The six that already parsed - they must keep parsing, unchanged.
        [TestCase("Kirby and the Forgotten Land [FitGirl Repack]")]
        [TestCase("Kirby and the Forgotten Land")]

        // The twelve that returned null.
        [TestCase("Kirby and the Forgotten Land [sakura] rar")]
        [TestCase("Kirby and the Forgotten Land (NSP)(Base Game) rar")]
        [TestCase("Kirby and the Forgotten Land (Portable)")]
        [TestCase("Kirby and the Forgotten Land [NSP]")]
        [TestCase("Kirby and the Forgotten Land [NSZ]")]
        [TestCase("Kirby and the Forgotten Land NSW VENOM")]
        [TestCase("Kirby and the Forgotten Land [v0]")]
        [TestCase("[Switch NSP] Kirby and the Forgotten Land")]

        // The bracketed-WORD prefix, isolated from the apostrophe: this shape
        // already worked, and pins that the leading group is not itself the bug.
        [TestCase("[Nintendo Switch] Kirby and the Forgotten Land [NSP][ENG]")]
        public void should_parse_live_switch_release_to_the_bare_game_title(string postTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Kirby and the Forgotten Land");
        }

        [Test]
        public void should_strip_the_switch_title_id_and_version_from_the_game_title()
        {
            var parsed = Parser.Parser.ParseGameTitle("Kirby and the Forgotten Land [01004D300C5AE000][v0] nsp");

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Kirby and the Forgotten Land");
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        [Test]
        public void should_keep_parsing_the_release_that_already_carried_a_platform_word()
        {
            var parsed = Parser.Parser.ParseGameTitle("Kirby and the Forgotten Land - Nintendo Switch");

            parsed.Should().NotBeNull();
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // A console release must never come back as PC: Unknown means "any" and
        // is safe, but pc is the value that lets a PC repack satisfy a Switch
        // entry. Covers all eighteen live titles.
        [TestCase("Kirby and the Forgotten Land [FitGirl Repack]")]
        [TestCase("Kirby and the Forgotten Land - Nintendo Switch")]
        [TestCase("Kirby and the Forgotten Land [01004D300C5AE000][v0] nsp")]
        [TestCase("Kirby and the Forgotten Land")]
        [TestCase("Kirby and the Forgotten Land [sakura] rar")]
        [TestCase("Kirby and the Forgotten Land (NSP)(Base Game) rar")]
        [TestCase("Kirby and the Forgotten Land (Portable)")]
        [TestCase("Kirby and the Forgotten Land [NSP]")]
        [TestCase("Kirby and the Forgotten Land [NSZ]")]
        [TestCase("Kirby and the Forgotten Land NSW VENOM")]
        [TestCase("Kirby and the Forgotten Land [v0]")]
        [TestCase("[Switch NSP] Kirby and the Forgotten Land")]
        public void should_never_parse_a_live_release_as_pc(string postTitle)
        {
            Parser.Parser.ParseGameTitle(postTitle).Platform.Should().NotBe(PlatformFamily.PC);
        }

        // The bracketed container names are the only Switch marker these
        // releases carry, and bracketed they are not file extensions either, so
        // the extension fallback never sees them.
        [TestCase("Kirby and the Forgotten Land [NSP]")]
        [TestCase("Kirby and the Forgotten Land [NSZ]")]
        [TestCase("Kirby and the Forgotten Land (NSP)(Base Game) rar")]
        [TestCase("Kirby and the Forgotten Land NSW VENOM")]
        [TestCase("[Switch NSP] Kirby and the Forgotten Land")]
        [TestCase("Game Title [XCI]")]
        public void should_detect_switch_from_a_container_token(string postTitle)
        {
            PlatformParser.ParsePlatform(postTitle).Should().Be(PlatformFamily.NintendoSwitch);
            PlatformParser.ParsePlatformString(postTitle).Should().Be("Switch");
        }

        // .nup is the Switch 2-only package container (#278): the same shapes
        // as the NSP ones above must strip to the bare title and place the
        // release on Switch 2, never on Switch.
        [TestCase("Mario Kart World [NUP]")]
        [TestCase("Mario Kart World NUP VENOM")]
        [TestCase("[Switch 2 NUP] Mario Kart World")]
        [TestCase("Mario Kart World [0100ABC000000000][v0] nup")]
        public void should_parse_nup_release_to_the_bare_title_on_switch_2(string postTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Mario Kart World");
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch2);
        }

        // Other console metadata shapes seen on real files.
        [TestCase("Game Title [Base]")]
        [TestCase("Game Title [UPD]")]
        [TestCase("Game Title [1.1.0]")]
        [TestCase("Game Title [US]")]
        [TestCase("Game Title (v65536) (v1.1.0) (Update)")]
        [TestCase("Game Title [0100152000022000][v65536] xci")]
        public void should_parse_console_metadata_shapes(string postTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Game Title");
        }

        // A leading bracketed WORD group - "[Nintendo Switch] ..." - is the
        // dominant Switch scene convention on the indexers in use. It is not the
        // same shape as "[Switch NSP]" above: the parse only survives if the
        // reduced title itself is parseable.
        [TestCase("[Nintendo Switch] Kirby's Return to Dream Land Deluxe [NSP][ENG]")]
        [TestCase("Kirby's Return to Dream Land Deluxe NSP")]
        [TestCase("Kirby's Return to Dream Land Deluxe [01007E3006DDA000][v0] nsp")]
        [TestCase("[Switch] Kirby's Return to Dream Land Deluxe [NSP]")]
        [TestCase("[NSW] Kirby's Return to Dream Land Deluxe")]
        public void should_parse_a_bracket_prefixed_switch_release(string postTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Kirby's Return to Dream Land Deluxe");
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // A leading bracket that is not a platform tag must keep whatever it
        // means today - the group tag stays a group tag, the title ID case
        // still yields the bare title.
        [Test]
        public void should_keep_a_leading_bracket_that_is_not_a_platform_tag()
        {
            var parsed = Parser.Parser.ParseGameTitle("[DL] Hollow Knight (2017)");

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Hollow Knight");
        }

        // An apostrophe in the FIRST word is what the bare-title fallback used
        // to reject; every later word already allowed one.
        [TestCase("Kirby's Return to Dream Land Deluxe", "Kirby's Return to Dream Land Deluxe")]
        [TestCase("Assassin's Creed", "Assassin's Creed")]
        [TestCase("Baldur's Gate 3", "Baldur's Gate 3")]
        [TestCase("Kirby and the Forgotten Land", "Kirby and the Forgotten Land")]
        public void should_parse_a_bare_title_whose_first_word_has_an_apostrophe(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
        }

        // Normalising is only ever a retry, so anything that does not need it
        // must be left completely alone.
        [TestCase("Kirby and the Forgotten Land")]
        [TestCase("Hytale")]
        [TestCase("ELDEN RING-PLAZA")]
        public void should_not_normalize_a_title_that_needs_no_stripping(string postTitle)
        {
            ConsoleTitleParser.Normalize(postTitle).Should().BeNull();
        }

        // A "(" nested inside a "[...]" group used to make the whole group
        // unmatchable, so nothing was stripped and the release parsed to null.
        [TestCase("[Nintendo Switch] Kirby and the Forgotten Land [NSP][RUS (Mod.)/ENG]")]
        [TestCase("[Nintendo Switch] Kirby and the Forgotten Land [NSP][RUS (Mod)/ENG]")]
        [TestCase("[Nintendo Switch] Kirby and the Forgotten Land [NSP][RUS(Mod.)/ENG]")]
        [TestCase("[Nintendo Switch] Kirby and the Forgotten Land [NSP][(Mod.)]")]
        [TestCase("[Nintendo Switch] Kirby and the Forgotten Land [NSP][RUS (Mod.) (Fix)/ENG]")]
        public void should_parse_a_console_release_with_parens_nested_in_a_bracket_group(string postTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Kirby and the Forgotten Land");
        }

        // The quieter half of the same bug: this one did not refuse, it swallowed
        // the bracket junk into GameTitle and failed later as an unknown game.
        [TestCase("Kirby and the Forgotten Land [RUS (Mod.) ENG]")]
        [TestCase("Kirby and the Forgotten Land [RUS (Mod.)/ENG]")]
        public void should_not_swallow_a_language_tag_into_the_game_title(string postTitle)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Kirby and the Forgotten Land");
        }

        // A name that is nothing but tags must not collapse to an empty string.
        [TestCase("[NSP]")]
        [TestCase("[v0]")]
        [TestCase("(Base Game)")]
        public void should_not_reduce_a_tag_only_name_to_nothing(string postTitle)
        {
            var normalized = ConsoleTitleParser.Normalize(postTitle);

            if (normalized != null)
            {
                normalized.Should().NotBeEmpty();
            }
        }

        // The platform a release is FOR, said after the name (#222 sweep of real
        // Switch release names: 116 of 721 carried one and 88 of them were read
        // with the phrase still in the title). These parse - they just parse
        // with "- Nintendo Switch" glued onto the game, so no retry ever fired.
        [TestCase("Metroid Dread - Nintendo Switch", "Metroid Dread")]
        [TestCase("Super Mario Odyssey - Nintendo Switch", "Super Mario Odyssey")]
        [TestCase("Super Smash Bros Ultimate for Nintendo Switch", "Super Smash Bros Ultimate")]
        [TestCase("Memories Off Collection for Switch", "Memories Off Collection")]
        [TestCase("Angry Birds Trilogy Switch port", "Angry Birds Trilogy")]
        [TestCase("Fire Emblem Engage [NSP] - Nintendo Switch", "Fire Emblem Engage")]
        [TestCase("Donkey Kong Bananza  Switch 1 port with Ounce2NX [NSP]", "Donkey Kong Bananza")]
        [TestCase("Metroid Dread - Nintendo Switch.xci", "Metroid Dread")]

        // Only the LAST phrase goes: "Nintendo Switch" is part of these names.
        [TestCase("Nintendo Switch Sports - Nintendo Switch", "Nintendo Switch Sports")]
        [TestCase("Game Boy: Nintendo Switch Online - Nintendo Switch", "Game Boy: Nintendo Switch Online")]
        public void should_parse_a_release_that_names_its_platform_after_the_game(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        [Test]
        public void should_place_a_trailing_switch_2_phrase_on_switch_2()
        {
            var parsed = Parser.Parser.ParseGameTitle("Mario Kart World - Nintendo Switch 2");

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Mario Kart World");
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch2);
        }

        // Not a trailing platform phrase: a title word, or a platform that is not
        // the last thing in the name.
        [TestCase("Kill Switch")]
        [TestCase("Nintendo Switch Sports")]
        [TestCase("Game Boy: Nintendo Switch Online")]
        [TestCase("Super Mario Party Jamboree Nintendo Switch 2 Edition")]
        [TestCase("Kirby and the Forgotten Land")]
        [TestCase("Game Name (2023) nsp")]
        public void should_not_strip_a_title_that_does_not_end_in_a_platform_phrase(string postTitle)
        {
            ConsoleTitleParser.RemoveTrailingTags(postTitle).Should().BeNull();
        }

        [TestCase("Metroid Dread - Nintendo Switch", "Metroid Dread")]
        [TestCase("Metroid Dread - Nintendo Switch.xci", "Metroid Dread")]
        [TestCase("Nintendo Switch Sports - Nintendo Switch", "Nintendo Switch Sports")]
        public void should_remove_the_trailing_platform_phrase(string postTitle, string expected)
        {
            ConsoleTitleParser.RemoveTrailingTags(postTitle).Should().Be(expected);
        }

        // Underscores stand in for spaces in a bare file name, and a dotted name
        // that lost its console tail has no group left for the dotted regexes.
        [TestCase("Super_Mario.xci", "Super Mario")]
        [TestCase("Pokemon_Lets_Go_Pikachu.xci", "Pokemon Lets Go Pikachu")]
        [TestCase("Pokemon_Lets_Go_Eevee.xci", "Pokemon Lets Go Eevee")]
        [TestCase("Mario_Kart_8_Deluxe_v002_NSW-HR.xci", "Mario Kart 8 Deluxe")]
        [TestCase("Mario.Tennis.Aces.xci", "Mario Tennis Aces")]
        public void should_parse_a_bare_console_file_name(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // A dotted name is only turned into words when a console tail came off
        // it: any other dotted name that fails to parse is not a console release
        // and keeps its dots, or stays unparsed.
        [Test]
        public void should_leave_a_dotted_name_without_a_console_tail_unparsed()
        {
            ConsoleTitleParser.Normalize("Game.Name.Unknown.Format").Should().BeNull();
        }

        [Test]
        public void should_keep_the_dots_of_a_dotted_name_without_a_console_tail()
        {
            ConsoleTitleParser.Normalize("Game.Title.v1.0.x264-Gamarr.zip").Should().Be("Game.Title.v1.0.x264-Gamarr");
        }

        // What a console release puts in FRONT of the game name.
        [TestCase("[HAC P AXSEA(JPN)]MONSTER HUNTER RISE[V1 1 1][XCI NSP DLC]", "MONSTER HUNTER RISE")]
        [TestCase("[ ] Animal Crossing New Horizons Update v1 1 2 NSW VENOM", "Animal Crossing New Horizons Update v1 1 2")]
        [TestCase("3DMGAME-Super.Mario.Odyssey.NSW", "Super Mario Odyssey")]
        public void should_strip_the_prefix_a_console_release_carries(string postTitle, string expected)
        {
            ConsoleTitleParser.Normalize(postTitle).Should().Be(expected);
        }

        [Test]
        public void should_parse_a_scene_name_with_a_leading_group_to_the_game_title()
        {
            var parsed = Parser.Parser.ParseGameTitle("3DMGAME-Super.Mario.Odyssey.NSW");

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Super Mario Odyssey");
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // The catalogue code in front of the name is the console's, not the
        // game's: it is only a code when it has the HAC-P-XXXXX shape.
        [TestCase("[DL] Hollow Knight (2017)")]
        [TestCase("[abc d efgh] Hollow Knight")]
        public void should_not_read_an_ordinary_leading_bracket_as_a_catalogue_code(string postTitle)
        {
            ConsoleTitleParser.Normalize(postTitle).Should().NotBe("Hollow Knight");
        }

        // A bracketed list of what the dump holds - "[NSP + XCI + Update 3.0.0]" -
        // parsed, but as a game whose name ended at the first "+" ("Game [NSP +"),
        // so it matched nothing (38 names in the sweep of real Switch releases).
        // The whole trailing run of tag groups goes, and the title is the game's.
        [TestCase("Luigi's Mansion 3 [NSP + XCI + NSZ + Update 1.2.0]", "Luigi's Mansion 3")]
        [TestCase("Super Mario Maker 2 [NSP + XCI + Update 3.0.0]", "Super Mario Maker 2")]
        [TestCase("Xenoblade Chronicles 2 [USA][NSP + XCI + DLCs + Update 2.0.2]", "Xenoblade Chronicles 2")]
        [TestCase("Resident Evil 4 {NSP + Update 1.0.1]", "Resident Evil 4")]
        [TestCase("The Legend of Heroes Trails of Cold Steel III [NSP + Update + DLC]", "The Legend of Heroes Trails of Cold Steel III")]

        // The tracker's tag groups around a title id and the container words after.
        [TestCase("Super Mario Party Jamboree [0100965017338000][v0][US](Dumped) xci", "Super Mario Party Jamboree")]
        [TestCase("Super Mario Party Jamboree [0100965017338000] [v1 1 0][US](SuperXCI) xci rar", "Super Mario Party Jamboree")]
        [TestCase("The Legend of Zelda Echoes of Wisdom [01008CF01BAAC000][v1 0 1][US](SuperXCI) xci part1 rar", "The Legend of Zelda Echoes of Wisdom")]
        [TestCase("Animal Crossing: New Horizons (Switch XCI)", "Animal Crossing: New Horizons")]

        // A game + its add-ons, said with "+" instead of in a bracket.
        [TestCase("Super Mario Party Jamboree + Update [SWITCH]", "Super Mario Party Jamboree")]
        [TestCase("[SWITCH] Pokken Tournament DX + Update [1.3.3] + DLC [XCI] [AIO]", "Pokken Tournament DX")]
        public void should_parse_a_dump_that_lists_its_parts_to_the_game_title(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // The year is the game's, not the dump's, so it survives the strip.
        [Test]
        public void should_keep_the_year_when_a_dump_tag_run_is_removed()
        {
            ConsoleTitleParser.RemoveTrailingTags("Game Title [NSP + Update 1.0.1] (2021)").Should().Be("Game Title (2021)");
        }

        // Without a dump marker in it, a trailing group may be part of the game.
        [TestCase("Game Title [Special Edition] (2021)")]
        [TestCase("Hollow Knight [FitGirl Repack]")]
        [TestCase("Mario + Rabbids Kingdom Battle")]
        public void should_not_strip_trailing_groups_that_carry_no_dump_marker(string postTitle)
        {
            ConsoleTitleParser.RemoveTrailingTags(postTitle).Should().BeNull();
        }

        // The bare-title fallback was ASCII only and refused ! & # and the
        // typographic dash and apostrophe, so titles with an accent, an
        // ampersand or an exclamation mark parsed to nothing (43 names in the
        // sweep of real Switch releases, 2 of them HTML-escaped by the tracker).
        [TestCase("[Switch NSP] Pok&eacute;mon Legends: Arceus", "Pokémon Legends: Arceus")]
        [TestCase("[Switch NSP] Asterix &amp; Obelix XXL 2", "Asterix & Obelix XXL 2")]
        [TestCase("[Switch] Pokémon Sword [D86E5AFC].xci", "Pokémon Sword")]
        [TestCase("Pokémon Scarlet - Nintendo Switch", "Pokémon Scarlet")]
        [TestCase("Pokémon Legends: Z-A - Nintendo Switch", "Pokémon Legends: Z-A")]
        [TestCase("Mario & Luigi: Brothership - Nintendo Switch", "Mario & Luigi: Brothership")]
        [TestCase("Mario & Luigi: Brothership [SWITCH]", "Mario & Luigi: Brothership")]
        [TestCase("BioShock 1 & 2 Remastered [NSP + Update + DLC]", "BioShock 1 & 2 Remastered")]
        [TestCase("Super Mario 3D World + Bowser’s Fury - Nintendo Switch", "Super Mario 3D World + Bowser’s Fury")]
        [TestCase("Button Button Up! [01004BF01A842000]", "Button Button Up!")]
        [TestCase("Pokemon - Let's Go, Eevee!.xci", "Pokemon - Let's Go, Eevee!")]
        [TestCase("Pokemon_ Let's Go_ Pikachu!.xci", "Pokemon Let's Go Pikachu!")]
        public void should_parse_a_title_with_an_accent_or_punctuation(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        [Test]
        public void should_parse_a_switch_2_title_with_a_full_width_colon()
        {
            var parsed = Parser.Parser.ParseGameTitle("Fire Emblem：Fortune's Weave [04007EF01F8AE000].xci");

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be("Fire Emblem：Fortune's Weave");
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch2);
        }

        // A title in a script with no case is read only once the console tags
        // are off the name: the catalogue code and the dump groups are what say
        // it is a dump's title and not any string.
        [TestCase("[HAC-P-ALGHB(JPN)]ロックマンX アニバーサリー コレクション 2[XCI]", "ロックマンX アニバーサリー コレクション 2")]
        [TestCase("[HAC-P-AAAAA(JPN)]ゼルダの伝説 ブレス オブ ザ ワイルド[v1.6.0][XCI+NSP+DLC+UPD]", "ゼルダの伝説 ブレス オブ ザ ワイルド")]
        [TestCase("[HAC-P-AQENA(JPN)]Cytus α[v1.0.3][XCI+UPD+CD+BK+攻略]", "Cytus α")]
        [TestCase("[HAC-P-AGY7A(JPN)]歧路旅人/オクトパストラベラー[v1.0.3][XCI+UPD+OSTx2+地图工具+官方替换封面+壁纸]", "歧路旅人/オクトパストラベラー")]
        [TestCase("[HAC-P-AR28A(JPN)]この世の果てで恋を唄う少女ＹＵ－ＮＯ[v1.0.3][XCI+UPD+BK+初回封入特典]", "この世の果てで恋を唄う少女ＹＵ－ＮＯ")]
        [TestCase("[HAC-P-AQTHA(JPN)]ソードアート・オンライン –ホロウ・リアリゼーション– DELUXE EDITION[v1.0.1][XCI+UPD+BK]", "ソードアート・オンライン –ホロウ・リアリゼーション– DELUXE EDITION")]
        [TestCase("[HAC-P-AF59A(JPN)]リディー＆スールのアトリエ ～不思議な絵画の錬金術士～[v1.0.6][XCI+DLC+UPD+BK+CD+BOOK]", "リディー＆スールのアトリエ ～不思議な絵画の錬金術士～")]
        [TestCase("[HAC-P-ASHEA~B(JPN)]スーパーロボット大戦T プレミアムアニメソング&サウンドエディション 早期購入特典[v1.0.4][限定版+通常版XCI+NSP+UPD+DLC+BK]", "スーパーロボット大戦T プレミアムアニメソング&サウンドエディション 早期購入特典")]
        [TestCase("[KTGS-S0398]リディー＆スールのアトリエ ～不思議な絵画の錬金術士～[v1.0.6][XCI+NSP+DLC+UPD+BK+CD+BOOK]", "リディー＆スールのアトリエ ～不思議な絵画の錬金術士～")]
        [TestCase("[BNEI-00065]テイルズ オブ ヴェスペリア REMASTER[v1.0.2][XCI+UPD+DLC+BK+BDRip]", "テイルズ オブ ヴェスペリア REMASTER")]
        [TestCase("[INTI-0005]Dragon Marked For Death 限定版 トレーダー特典[Ver.2.1.1][OST+BK+XCI+DLC]", "Dragon Marked For Death 限定版 トレーダー特典")]
        public void should_parse_a_title_in_another_script_behind_a_catalogue_code(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // What a dump's tags leave between the name and the container they anchor on
        // is no part of the name either: the platform phrase ("- Nintendo Switch NSP")
        // and the groups of a catalogue name ("(World) (En Ja Fr) (Rev 2) xci"). The
        // number glued to "Caligula2" is a word of the title once the tags are off.
        [TestCase("Okami HD - Nintendo Switch NSP", "Okami HD")]
        [TestCase("Caligula2 - Nintendo Switch - NSP", "Caligula2")]
        [TestCase("Legend of Zelda  The  Breath of the Wild (World) (En Ja Fr De Es It Nl Ru) (Rev 2) xci", "Legend of Zelda The Breath of the Wild")]
        [TestCase("Donkey Kong Country  Tropical Freeze (World) (En Ja Fr De Es It) (Rev 1) xci", "Donkey Kong Country Tropical Freeze")]
        public void should_strip_what_the_tags_leave_before_the_container_they_anchor_on(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // A name that starts with one capital letter, a number or an ordinal is a
        // title on a dump's name that has been cleaned (the title id is the
        // evidence), and nothing on a name that has not: "A Game", "30 Rock".
        [TestCase("A Simple Life [010025401F552000]", "A Simple Life")]
        [TestCase("I Am Titan [0100AC801EC06000]", "I Am Titan")]
        [TestCase("50 Pinch Barrage! [010015601EDC8000]", "50 Pinch Barrage!")]
        [TestCase("8th Millennium   War Against The Pagan Gods [010016B01B956000]", "8th Millennium War Against The Pagan Gods")]
        public void should_parse_a_title_that_starts_with_a_letter_or_number_on_a_cleaned_name(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        [TestCase("A Game")]
        [TestCase("30 Rock")]
        [TestCase("Caligula2")]
        [TestCase("Backup_slsgdgfcs")]
        public void should_not_read_an_uncleaned_name_the_fallback_never_read(string postTitle)
        {
            Parser.Parser.ParseGameTitle(postTitle).Should().BeNull();
        }

        // Underscores are only turned into spaces for a name that carries a
        // console marker: a hash or a file name with underscores stays unparsed.
        [TestCase("Backup_slsgdgfcs")]
        [TestCase("Aaaa_Bbbb_3_The_Cccc_Dddd")]
        public void should_not_normalise_underscores_without_a_console_marker(string postTitle)
        {
            ConsoleTitleParser.Normalize(postTitle).Should().BeNull();
        }

        // A port note ("(homebrew port)") says where the release came from. It sat
        // between the game name and the platform phrase, so the title regexes either
        // refused the name or read the note into the game (25 of the 721 sweep
        // names). The platform inside it is the SOURCE: the release is for Switch.
        [TestCase("Call of Duty World at War (homebrew port) for Nintendo Switch [NSP]", "Call of Duty World at War")]
        [TestCase("Geometry Dash 1 4 (homebrew ports) for Nintendo Switch [NSP]", "Geometry Dash 1 4")]
        [TestCase("Soulcalibur II NX (homebrew port) for Nintendo Switch [NSP]", "Soulcalibur II NX")]
        [TestCase("Tekken 6 (homebrew port) for Nintendo Switch", "Tekken 6")]
        [TestCase("Mewgenics (port from NSW2  Ounce2NX) for Nintendo Switch [NSP]", "Mewgenics")]
        [TestCase("Dishonored (homebrew port   DLC) for Nintendo Switch [NSP]", "Dishonored")]
        [TestCase("Dishonored (homebrew port + DLC) for Nintendo Switch [NSP]", "Dishonored")]
        [TestCase("Fear and Hunger (homebrew port + Update 1.2) for Nintendo Switch [NSP]", "Fear and Hunger")]
        public void should_parse_a_homebrew_port_to_the_game_for_switch(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
            parsed.ContentType.Should().Be(ReleaseContentType.Unknown);
        }

        // The scene shapes (#222): a tag in front of the platform tag, the group
        // written after a space or followed by another tag, and a group written in
        // front of the name.
        [TestCase("3DMGAME-Splatoon.2.EUR.NSW", "Splatoon 2")]
        [TestCase("3DMGAME-Mario Kart 8 Deluxe PROPER NSW", "Mario Kart 8 Deluxe")]
        [TestCase("3DMGAME Mario Kart 8 Deluxe PROPER NSW", "Mario Kart 8 Deluxe")]
        [TestCase("Splatoon 2 (US) PROPER NSW", "Splatoon 2")]
        [TestCase("Mario Kart 8 Deluxe (RF) PROPER NSW", "Mario Kart 8 Deluxe")]
        [TestCase("The Legend of Zelda Breath of the Wild (RF)  PROPER NSW", "The Legend of Zelda Breath of the Wild")]
        [TestCase("Tales of Autumn REPACK NSW TRB", "Tales of Autumn")]
        [TestCase("Super.Mario.Odyssey.NSW-BigBlueBox PROPER", "Super Mario Odyssey")]
        [TestCase("Splatoon 2 EUR NSW BigBlueBox", "Splatoon 2")]
        [TestCase("1.2.Switch.PROPER.NSW-BigBlueBox", "1 2 Switch")]
        [TestCase("Donkey.Kong.Country.Tropical.Freeze.NSW-BigBlueBox-cut", "Donkey Kong Country Tropical Freeze")]
        public void should_parse_a_scene_name_whose_tail_holds_more_than_region_and_group(string postTitle, string expected)
        {
            var parsed = Parser.Parser.ParseGameTitle(postTitle);

            parsed.Should().NotBeNull();
            parsed.GameTitle.Should().Be(expected);
            parsed.Platform.Should().Be(PlatformFamily.NintendoSwitch);
        }

        // A tag that is scene metadata on a console name is just a word on any
        // other: PROPER anchors only in front of a dump token.
        [TestCase("Super Mario Odyssey PROPER")]
        [TestCase("Game Name PROPER PC")]
        [TestCase("Highway Patrol NSW Sydney")]
        public void should_not_strip_a_scene_tag_that_is_not_in_front_of_a_dump_token(string postTitle)
        {
            ConsoleTitleParser.RemoveRegionMetadata(postTitle).Should().BeNull();
        }
    }
}
