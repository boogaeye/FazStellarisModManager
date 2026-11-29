using System.Text;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class VassalCatalogTests
{
    static readonly string Lf = MarketFixture.Lf;
    static readonly string Tab = ((char)9).ToString();

    // The synthetic game with names, as the Addons tab reads it.
    static readonly VassalCatalog Game = Build();

    static VassalCatalog Build()
    {
        using var f = VassalFixture.Game();
        var catalog = f.VassalCatalog(VassalFixture.Names());
        Assert.Empty(f.Warnings);
        return catalog;
    }

    [Fact]
    public void Terms_come_with_their_values_in_load_order()
    {
        Assert.Equal(["specialist_type", "subject_expand", "resource_subsidies", "joins_overlord_wars", "subject_holdings_limit", "protectorate", "subject_loyalty"],
            Game.Terms.Select(t => t.Key));
        var specialist = Game.FindTerm("SPECIALIST_TYPE")!;
        Assert.Equal(("specialist_type", "specialist_type", true, false), (specialist.Name, specialist.TermType, specialist.Hidden, specialist.IsResource));
        Assert.Equal(["specialist_none", "specialist_guard"], specialist.Values.Select(v => v.Key));
        var expand = Game.FindTerm("subject_expand")!;
        Assert.Equal(("Expansion", "discrete", false), (expand.Name, expand.TermType, expand.Hidden));
        Assert.Equal(["subject_can_expand", "subject_cannot_expand", "subject_expand_guarded"], expand.Values.Select(v => v.Key));
        Assert.Equal(("Expansion Permitted", "subject_expand"), (expand.Values[0].Name, expand.Values[0].Term));
        Assert.True(Game.FindTerm("resource_subsidies")!.IsResource);
        Assert.Equal(["resource_subsidies_basic", "resource_subsidies_advanced", "resource_subsidies_strategic", "resource_subsidies_unity"],
            Game.FindTerm("resource_subsidies")!.Values.Select(v => v.Key));
        Assert.Equal("subject_holdings_limit", Game.FindTermValue("Subject_Holdings_Limit_1")!.Term);
        Assert.Null(Game.FindTerm("specialist_none"));
        Assert.Null(Game.FindTermValue("subject_expand"));
        Assert.Equal(Game.Terms.Sum(t => t.Values.Count), Game.TermValues.Count);
    }

    [Fact]
    public void Values_whose_potential_names_a_preset_are_locked()
    {
        bool Locked(string key) => Game.FindTermValue(key)!.Locked;

        Assert.True(Locked("specialist_guard"));
        Assert.True(Locked("subject_is_protectorate"));
        Assert.True(Locked("subject_expand_guarded"));
        Assert.True(Locked("resource_subsidies_unity"));
        // Not when the preset is only excluded, only named in "possible", or the potential names none.
        Assert.False(Locked("subject_is_not_protectorate"));
        Assert.False(Locked("subject_cannot_expand"));
        Assert.False(Locked("specialist_none"));
        Assert.False(Locked("resource_subsidies_basic"));
    }

    [Fact]
    public void Presets_are_read_with_their_terms_weights_and_texts()
    {
        Assert.Equal(["preset_vassal", "preset_tributary", "preset_guard", "preset_protectorate", "preset_release", "preset_vassal_ai"],
            Game.Presets.Select(p => p.Key));

        var vassal = Game.FindPreset("PRESET_VASSAL")!;
        Assert.Equal(("Vassal", "A subject with few rights.", "Little self-rule."), (vassal.Name, vassal.Description, vassal.Flavor));
        Assert.Equal(("GFX_diplomacy_status_is_vassal", false, (string?)null, true, (string?)null), (vassal.Icon, vassal.Hidden, vassal.Parent, vassal.AiProposes, vassal.SpecialistType));
        Assert.Equal([new PresetTerm("specialist_type", "specialist_none"), new PresetTerm("subject_expand", "subject_can_expand"),
            new PresetTerm("joins_overlord_wars", "joins_overlord_wars_all")], vassal.DiscreteTerms);
        Assert.Empty(vassal.ResourceTerms);
        Assert.Equal((100, 25), (vassal.OverlordWeight, vassal.SubjectWeight));
        Assert.Equal(("Base game", VassalFixture.PresetsFile), (vassal.SourceName, vassal.FileName));
        Assert.True(vassal.Shown);

        var tributary = Game.FindPreset("preset_tributary")!;
        Assert.Equal(("Tributary", "", ""), (tributary.Name, tributary.Description, tributary.Flavor));
        Assert.False(tributary.AiProposes);
        Assert.Equal([new PresetResourceTerm("resource_subsidies_basic", 0.3)], tributary.ResourceTerms);
        Assert.Equal((90, (int?)null), (tributary.OverlordWeight, tributary.SubjectWeight));

        var release = Game.FindPreset("preset_release")!;
        Assert.Equal(("preset_release", (string?)null, true, false, false), (release.Name, release.Icon, release.Hidden, release.AiProposes, release.Shown));
        var ai = Game.FindPreset("preset_vassal_ai")!;
        Assert.Equal(("preset_vassal", false, VassalFixture.AiPresetsFile), (ai.Parent, ai.Shown, ai.FileName));
        Assert.Equal(["preset_vassal", "preset_tributary", "preset_guard", "preset_protectorate"], Game.Presets.Where(p => p.Shown).Select(p => p.Key));
    }

    [Fact]
    public void A_specialist_preset_gets_its_specialist_icon_and_resolved_weights()
    {
        var guard = Game.FindPreset("preset_guard")!;

        Assert.Equal(("specialist_guard", "GFX_diplomacy_specialist_subject_guard"), (guard.SpecialistType, guard.Icon));
        Assert.Equal([new PresetTerm("specialist_type", "specialist_guard")], guard.DiscreteTerms);
        Assert.Equal([new PresetResourceTerm("resource_subsidies_basic", -0.3)], guard.ResourceTerms);
        Assert.Equal((50, (int?)null), (guard.OverlordWeight, guard.SubjectWeight));
    }

    [Fact]
    public void The_potential_text_is_the_raw_block_with_the_files_variables_inlined()
    {
        Assert.Equal(Lf + Tab + Tab + "from = { is_megacorp = no }" + Lf + Tab + Tab + "tech_unlocked_ratio = { who = from ratio >= 0.4 }" + Lf + Tab,
            Game.FindPreset("preset_vassal")!.PotentialText);
        // Each file's own variables.
        Assert.Equal(" tech_unlocked_ratio = { who = from ratio >= 0.6 } ", Game.FindPreset("preset_vassal_ai")!.PotentialText);
        Assert.Equal(" always = yes ", Game.FindPreset("preset_tributary")!.PotentialText);
        Assert.Null(Game.FindPreset("preset_guard")!.PotentialText);
    }

    [Fact]
    public void Potential_text_keeps_unknown_and_global_variables_and_uses_lf()
    {
        using var f = new MarketFixture()
            .Base("common/scripted_variables/00_vars.txt", "@global_ratio = 0.9")
            .Base(VassalFixture.PresetsFile, MarketFixture.LfText("""
                @local = 0.25
                @chained = @local
                preset_x = {
                	potential = {
                		ratio >= @local
                		ratio >= @chained
                		ratio >= @global_ratio
                		ratio >= @missing
                	}
                }
                """).Replace(Lf, MarketFixture.Crlf));

        var p = f.VassalCatalog().FindPreset("preset_x")!;

        Assert.Equal(Lf + Tab + Tab + "ratio >= 0.25" + Lf + Tab + Tab + "ratio >= 0.25" + Lf + Tab + Tab + "ratio >= @global_ratio"
            + Lf + Tab + Tab + "ratio >= @missing" + Lf + Tab, p.PotentialText);
    }

    [Fact]
    public void Groups_are_the_contribution_values_with_resolved_numbers()
    {
        Assert.Equal(["resource_subsidies_basic", "resource_subsidies_advanced", "resource_subsidies_strategic", "resource_subsidies_unity"], Game.Groups.Select(g => g.Key));

        var basic = Game.FindGroup("RESOURCE_SUBSIDIES_BASIC")!;
        Assert.Equal("Basic", basic.Name);
        Assert.Equal(["energy", "minerals", "food"], basic.Resources);
        Assert.Equal((0.5, 5.0, -0.75, 0.75), (basic.Weight, basic.MonthlyMultiplier, basic.BaseMin, basic.BaseMax));
        Assert.Equal(((string?)null, false), (basic.PotentialText, basic.Locked));
        Assert.Equal(("Base game", VassalFixture.ValuesFile), (basic.SourceName, basic.FileName));

        var advanced = Game.FindGroup("resource_subsidies_advanced")!;
        Assert.Equal((0.5, (double?)null), (advanced.Weight, advanced.MonthlyMultiplier));
        Assert.Equal("resource_subsidies_strategic", Game.FindGroup("resource_subsidies_strategic")!.Name);

        // Without resource_min or resource_max (or their base), the range is the game's limit.
        var unity = Game.FindGroup("resource_subsidies_unity")!;
        Assert.Equal((-0.75, 0.75, (double?)null), (unity.BaseMin, unity.BaseMax, unity.Weight));
        Assert.Equal((" agreement_preset = preset_purger ", true), (unity.PotentialText, unity.Locked));
        Assert.Equal(0.75, advanced.BaseMax);
        Assert.Null(Game.FindGroup("subject_can_expand"));
    }

    [Fact]
    public void Effective_ranges_apply_each_presets_modifiers_in_order()
    {
        var basic = Game.FindGroup("resource_subsidies_basic")!;

        // A plain "agreement_preset = …" and an OR of them both count; later modifiers win.
        Assert.Equal(new GroupRangeInfo(-0.45, 0.45, false), basic.RangeFor("preset_vassal"));
        Assert.Equal(new GroupRangeInfo(0.3, 0.75, false), basic.RangeFor("preset_tributary"));
        Assert.Equal(new GroupRangeInfo(0.3, 0.75, false), basic.RangeFor("PRESET_SUBSIDIARY"));
        Assert.Equal(new GroupRangeInfo(-0.75, 0.45, false), basic.RangeFor("preset_protectorate"));
        // Presets no modifier names get the base range.
        Assert.Equal(new GroupRangeInfo(-0.75, 0.75, false), basic.RangeFor("preset_faz_new"));
        Assert.Equal(new GroupRangeInfo(-0.75, 0.75, false), basic.OtherRange);
    }

    [Fact]
    public void A_modifier_naming_a_preset_with_other_conditions_marks_its_range_tiered()
    {
        var basic = Game.FindGroup("resource_subsidies_basic")!;

        // set -0.3 for the preset, then -0.45 at tier 2: the range is the plain one, tier-dependent.
        Assert.Equal(new GroupRangeInfo(-0.75, -0.3, true), basic.RangeFor("preset_guard"));
        Assert.False(basic.RangeFor("preset_vassal").Tiered);
    }

    [Fact]
    public void Modifiers_without_a_preset_count_for_every_preset()
    {
        var advanced = Game.FindGroup("resource_subsidies_advanced")!;

        // "set = 0" without conditions applies to all; the max only changes under another condition, so every range depends on more.
        Assert.Equal(new GroupRangeInfo(0, 0.75, true), advanced.OtherRange);
        Assert.Equal(new GroupRangeInfo(-0.3, 0.75, true), advanced.RangeFor("preset_vassal"));
        Assert.Equal(new GroupRangeInfo(0, 0.75, true), advanced.RangeFor("preset_tributary"));
        Assert.Equal(new GroupRangeInfo(-0.75, 0.75, false), Game.FindGroup("resource_subsidies_strategic")!.RangeFor("preset_vassal"));
    }

    [Fact]
    public void The_winning_file_per_path_is_read_and_later_definitions_win()
    {
        using var f = VassalFixture.Game()
            // Mod A's copy of the term values file replaces it whole; its zz file redefines the basic group with its own variables.
            .Mod("Mod A", VassalFixture.ValuesFile, """
                subject_can_expand = { term = subject_expand }
                resource_subsidies_basic = { term = resource_subsidies resources = { energy } }
                resource_subsidies_advanced = { term = resource_subsidies resources = { alloys } }
                """)
            .Mod("Mod A", "common/agreement_term_values/zz_moda.txt", """
                @low = -0.5
                resource_subsidies_basic = {
                	term = resource_subsidies
                	resources = { food minerals }
                	subsidy_multiplier = 2
                	resource_min = { base = @low modifier = { set = @low agreement_preset = preset_faz_mod } }
                }
                """)
            .Mod("Mod B", "common/agreement_presets/00_agreement_presets.txt", "preset_mod = { icon = \"GFX_diplomacy_status_is_vassal\" }")
            .Mod("Mod B", "common/agreement_terms/zz_modb.txt", "subject_expand = { term_type = discrete hidden = yes }");

        var c = f.VassalCatalog();

        Assert.Equal(["subject_can_expand", "resource_subsidies_basic", "resource_subsidies_advanced"], c.TermValues.Select(v => v.Key));
        var basic = c.FindGroup("resource_subsidies_basic")!;
        Assert.Equal(["food", "minerals"], basic.Resources);
        Assert.Equal((2.0, -0.5, 0.75), (basic.Weight, basic.BaseMin, basic.BaseMax));
        Assert.Equal(new GroupRangeInfo(-0.5, 0.75, false), basic.RangeFor("preset_faz_mod"));
        Assert.Equal(("Mod A", "common/agreement_term_values/zz_moda.txt"), (basic.SourceName, basic.FileName));
        Assert.Equal(["preset_mod", "preset_vassal_ai"], c.Presets.Select(p => p.Key));
        Assert.True(c.FindTerm("subject_expand")!.Hidden);
        Assert.Empty(f.Warnings);
    }

    [Fact]
    public void Files_are_the_winning_term_value_and_preset_files_with_their_bytes()
    {
        using var f = VassalFixture.Game()
            .Bytes("Mod A", VassalFixture.ValuesFile, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("resource_subsidies_basic = { term = resource_subsidies }" + Lf)]);

        var c = f.VassalCatalog();

        Assert.Equal([VassalFixture.ValuesFile, VassalFixture.PresetsFile, VassalFixture.AiPresetsFile], c.Files.Select(x => x.Path));
        var values = c.Files[0];
        Assert.Equal("Mod A", values.SourceName);
        Assert.Equal(["resource_subsidies_basic"], values.Keys);
        Assert.Equal(0xEF, values.Bytes[0]);
        Assert.Equal(["preset_vassal", "preset_tributary", "preset_guard", "preset_protectorate", "preset_release"], c.Files[1].Keys);
        Assert.Equal(VassalFixture.Presets, Encoding.UTF8.GetString(c.Files[1].Bytes));
    }

    [Fact]
    public void Sprites_are_the_subject_icons()
    {
        Assert.Equal(["GFX_diplomacy_specialist_subject_guard", "GFX_diplomacy_status_is_protectorate", "GFX_diplomacy_status_is_tributary", "GFX_diplomacy_status_is_vassal"],
            Game.Sprites.Select(s => s.Name));
        Assert.Equal("gfx/interface/icons/diplomacy/diplomacy_isvassal.dds", Game.FindSprite("gfx_diplomacy_status_is_VASSAL")!.TextureFile);
        Assert.Null(Game.FindSprite("GFX_diplomacy_has_vassal"));
        Assert.Null(Game.FindSprite(""));
    }

    [Fact]
    public void Resources_are_the_strategic_resource_keys()
    {
        Assert.Equal(["energy", "minerals", "food", "alloys", "consumer_goods", "volatile_motes", "exotic_gases", "rare_crystals", "sr_dark_matter", "sr_zro",
            "sr_living_metal", "nanites", "unity"], Game.Resources);
        Assert.True(Game.HasResource("SR_ZRO"));
        Assert.False(Game.HasResource("influence"));
    }

    [Fact]
    public void Names_fall_back_to_the_keys_without_localisation()
    {
        using var f = VassalFixture.Game();

        var c = f.VassalCatalog();

        Assert.Equal(("preset_vassal", "", ""), (c.FindPreset("preset_vassal")!.Name, c.FindPreset("preset_vassal")!.Description, c.FindPreset("preset_vassal")!.Flavor));
        Assert.Equal("resource_subsidies_basic", c.FindGroup("resource_subsidies_basic")!.Name);
        Assert.Equal("subject_can_expand", c.FindTermValue("subject_can_expand")!.Name);
        Assert.Equal(Game.Groups.Select(g => g.RangeFor("preset_guard")), c.Groups.Select(g => g.RangeFor("preset_guard")));
    }

    [Fact]
    public async Task LoadIcons_loads_sprite_icons_on_request()
    {
        using var f = VassalFixture.Game()
            .Bytes("Base game", "gfx/interface/icons/diplomacy/diplomacy_isvassal.dds", DdsBuilder.Bgra32(1, 1, (255, 0, 0, 255)))
            .Bytes("Mod A", "gfx/interface/icons/diplomacy/diplomacy_specialist_subject_guard.dds", DdsBuilder.Bgra32(1, 1, (0, 255, 0, 255)));
        var catalog = f.VassalCatalog();

        var withIcons = catalog.LoadIcons(f.Sources, new IconCache(Path.Combine(f.TempPath, "cache")));

        Assert.Null(catalog.IconUri("GFX_diplomacy_status_is_vassal"));
        var vassal = withIcons.IconUri("GFX_diplomacy_status_is_vassal");
        Assert.StartsWith("data:image/png;base64,", vassal);
        Assert.Same(vassal, withIcons.IconUri("gfx_diplomacy_status_is_vassal"));
        Assert.StartsWith("data:image/png;base64,", await withIcons.IconUriAsync("GFX_diplomacy_specialist_subject_guard"));
        Assert.True(withIcons.IconUriAsync("GFX_diplomacy_specialist_subject_guard").IsCompletedSuccessfully);
        Assert.Null(withIcons.IconUri("GFX_diplomacy_status_is_tributary")); // no texture file
        Assert.Null(withIcons.IconUri("GFX_diplomacy_has_vassal"));
        Assert.Null(await withIcons.IconUriAsync("GFX_missing"));
        Assert.Equal(catalog.Sprites, withIcons.Sprites);
        Assert.Same(catalog.Presets, withIcons.Presets);
    }

    [Fact]
    public void Empty_sources_give_an_empty_catalog()
    {
        using var f = new MarketFixture();

        var c = f.VassalCatalog();

        Assert.Empty(c.Terms);
        Assert.Empty(c.Presets);
        Assert.Empty(c.Groups);
        Assert.Empty(c.Sprites);
        Assert.Empty(c.Resources);
        Assert.Empty(c.Files);
        Assert.Empty(VassalCatalog.Empty.Presets);
        Assert.Null(VassalCatalog.Empty.FindPreset("preset_vassal"));
    }
}
