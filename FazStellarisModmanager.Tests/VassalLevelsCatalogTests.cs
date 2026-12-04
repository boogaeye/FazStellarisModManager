using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>What the vassal catalog reads for specialist subject types: the specialists, a preset's specialist and the per-level ranges.</summary>
public class VassalLevelsCatalogTests
{
    static readonly VassalCatalog Game = Build();

    static VassalCatalog Build()
    {
        using var f = VassalFixture.GameWithSpecialists();
        var catalog = f.VassalCatalog(VassalFixture.Names());
        Assert.Empty(f.Warnings);
        return catalog;
    }

    [Fact]
    public void Specialists_are_read_with_icons_ethic_levels_and_xp_through_variables()
    {
        Assert.Equal(["specialist_bulwark", "specialist_scholarium"], Game.Specialists.Select(s => s.Key));

        var bulwark = Game.FindSpecialist("SPECIALIST_BULWARK")!;
        Assert.Equal(("GFX_diplomacy_specialist_subject_bulwark", "GFX_diplomacy_specialist_subject_bulwark_large", "ethic_militarist"),
            (bulwark.Icon, bulwark.IconLarge, bulwark.PreferredEthic));
        Assert.Equal(3, bulwark.LevelCount);
        // The XP to leave each level: the last level has none.
        Assert.Equal(new double?[] { 1200, 3600, null }, bulwark.LevelXp);

        var scholarium = Game.FindSpecialist("specialist_scholarium")!;
        Assert.Equal((2, (string?)null), (scholarium.LevelCount, scholarium.PreferredEthic));
        Assert.Equal(new double?[] { 600, null }, scholarium.LevelXp);
    }

    [Fact]
    public void The_any_specialist_is_not_a_specialist()
    {
        Assert.Null(Game.FindSpecialist("any"));
        Assert.DoesNotContain(Game.Specialists, s => s.Key == "any");
    }

    [Fact]
    public void Perk_keys_and_term_values_are_available_for_clash_checks()
    {
        Assert.True(Game.HasPerk("bulwark_1_modifier"));
        Assert.True(Game.HasPerk("BULWARK_1_OVERLORD_MODIFIER"));
        Assert.False(Game.HasPerk("bulwark_9_modifier"));
        Assert.Equal(6, Game.Perks.Count);
        Assert.NotNull(Game.FindTermValue("specialist_bulwark"));
    }

    [Fact]
    public void A_catalog_without_the_specialist_files_has_none()
    {
        using var f = VassalFixture.Game();
        var c = f.VassalCatalog();

        Assert.Empty(c.Specialists);
        Assert.Empty(c.Perks);
        Assert.Null(c.FindSpecialist("specialist_bulwark"));
        Assert.Empty(VassalCatalog.Empty.Specialists);
    }

    [Fact]
    public void A_mod_replaces_the_specialist_file_and_adds_its_own()
    {
        using var f = VassalFixture.GameWithSpecialists()
            .Mod("Other mod", VassalFixture.SpecialistTypesFile, "specialist_other = { levels = { { } { } } }")
            .Mod("Other mod", "common/specialist_subject_perks/50_other.txt", "other_perk = { }");
        var c = f.VassalCatalog();

        Assert.Equal(["specialist_other"], c.Specialists.Select(s => s.Key));
        Assert.Equal(2, c.FindSpecialist("specialist_other")!.LevelCount);
        Assert.True(c.HasPerk("other_perk"));
        Assert.True(c.HasPerk("bulwark_1_modifier"));
    }

    [Fact]
    public void A_preset_gets_the_specialist_of_its_term_value()
    {
        // The value's own key.
        Assert.Equal("specialist_bulwark", Game.FindPreset("preset_bulwark")!.Specialist);
        // The value's convert_to_specialist, when it names another key.
        Assert.Equal("specialist_scholarium", Game.FindPreset("preset_scholarium")!.Specialist);
        // None, an unknown value, a preset without the term, and the synthetic game's own specialist-less presets.
        Assert.Null(Game.FindPreset("preset_plain")!.Specialist);
        Assert.Null(Game.FindPreset("preset_mystery")!.Specialist);
        Assert.Null(Game.FindPreset("preset_vassal")!.Specialist);
        Assert.Null(Game.FindPreset("preset_protectorate")!.Specialist);
        // specialist_guard is a known value, so its key is the specialist's, whether or not a specialist file defines it.
        Assert.Equal("specialist_guard", Game.FindPreset("preset_guard")!.Specialist);
    }

    [Fact]
    public void A_range_at_a_level_applies_that_tiers_modifiers_in_file_order()
    {
        var tiers = Game.FindGroup("resource_subsidies_tiers")!;

        Assert.Equal(new GroupRangeInfo(-0.3, -0.3, true), tiers.RangeFor("preset_bulwark"));
        Assert.Equal(new GroupRangeInfo(-0.3, -0.3, true), tiers.RangeFor("preset_bulwark", 1));
        Assert.Equal(new GroupRangeInfo(-0.45, -0.45, true), tiers.RangeFor("preset_bulwark", 2));
        // Tier 3 has an entry for the maximum only: the minimum is the level I value.
        Assert.Equal(new GroupRangeInfo(-0.3, -0.6, true), tiers.RangeFor("preset_bulwark", 3));
        Assert.Equal(new GroupRangeInfo(-0.3, -0.3, true), tiers.RangeFor("PRESET_BULWARK", 1));
    }

    [Fact]
    public void A_preset_without_tier_modifiers_has_the_same_range_at_every_level()
    {
        var tiers = Game.FindGroup("resource_subsidies_tiers")!;

        Assert.Equal(new GroupRangeInfo(-0.75, 0.45, false), tiers.RangeFor("preset_scholarium", 2));
        Assert.Equal(tiers.RangeFor("preset_scholarium"), tiers.RangeFor("preset_scholarium", 3));
        Assert.False(tiers.RangeFor("preset_vassal", 2).Tiered);
        Assert.Equal(tiers.OtherRange, tiers.RangeFor("preset_faz_new", 3));
    }

    [Fact]
    public void Levels_outside_one_to_three_are_clamped()
    {
        var tiers = Game.FindGroup("resource_subsidies_tiers")!;

        Assert.Equal(tiers.RangeFor("preset_bulwark", 1), tiers.RangeFor("preset_bulwark", 0));
        Assert.Equal(tiers.RangeFor("preset_bulwark", 1), tiers.RangeFor("preset_bulwark", -4));
        Assert.Equal(tiers.RangeFor("preset_bulwark", 3), tiers.RangeFor("preset_bulwark", 4));
    }

    [Fact]
    public void A_tier_modifier_with_other_conditions_is_not_applied_but_marks_the_range_tiered()
    {
        using var f = VassalFixture.GameWithSpecialists()
            .Mod("Other mod", "common/agreement_term_values/50_other.txt", """
                resource_subsidies_odd = {
                	term = resource_subsidies
                	resources = { unity }
                	resource_max = {
                		base = 0.75
                		modifier = { set = 0.3 agreement_preset = preset_bulwark }
                		modifier = { set = 0.2 agreement_preset = preset_bulwark specialist_tier = 2 has_country_flag = rich }
                		modifier = { set = 0.1 agreement_preset = preset_bulwark specialist_tier = 3 }
                		modifier = { set = 0.05 specialist_tier = 3 }
                	}
                }
                """);
        var odd = f.VassalCatalog().FindGroup("resource_subsidies_odd")!;

        Assert.Equal(0.3, odd.RangeFor("preset_bulwark", 2).Max);
        Assert.Equal(0.1, odd.RangeFor("preset_bulwark", 3).Max);
        Assert.True(odd.RangeFor("preset_bulwark", 2).Tiered);
    }

    [Fact]
    public void A_tier_condition_may_be_an_or_of_tiers_and_the_presets_an_or_of_presets()
    {
        var group = Game.FindGroup("resource_subsidies_or_tiers")!;

        // The game's Prospectorium shape: preset + has_active_specialization + OR = { specialist_tier = 2 specialist_tier = 3 }.
        Assert.Equal(-0.75, group.RangeFor("preset_bulwark", 1).Min);
        Assert.Equal(0.3, group.RangeFor("preset_bulwark", 2).Min);
        // Tier 3 also matches the later modifier (an OR of presets, tier 3): the last one wins.
        Assert.Equal(0.1, group.RangeFor("preset_bulwark", 3).Min);
        Assert.Equal((-0.75, 0.1), (group.RangeFor("preset_scholarium", 1).Min, group.RangeFor("preset_scholarium", 3).Min));
        Assert.Equal(-0.75, group.RangeFor("preset_scholarium", 2).Min);
        Assert.True(group.RangeFor("preset_scholarium", 2).Tiered);
    }

    [Fact]
    public void The_synthetic_guard_tier_without_has_active_specialization_counts()
    {
        var basic = Game.FindGroup("resource_subsidies_basic")!;

        Assert.Equal(new GroupRangeInfo(-0.75, -0.3, true), basic.RangeFor("preset_guard", 1));
        Assert.Equal(new GroupRangeInfo(-0.75, -0.45, true), basic.RangeFor("preset_guard", 2));
        Assert.Equal(new GroupRangeInfo(-0.75, -0.3, true), basic.RangeFor("preset_guard", 3));
        Assert.Equal(basic.RangeFor("preset_vassal"), basic.RangeFor("preset_vassal", 2));
    }
}
