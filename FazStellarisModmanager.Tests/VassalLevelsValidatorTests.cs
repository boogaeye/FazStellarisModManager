using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>The errors and warnings of subject type bonuses and levels, and of the level ranges of changes to the game's specialist types.</summary>
public class VassalLevelsValidatorTests
{
    const string Basic = "resource_subsidies_basic";
    const string Strategic = "resource_subsidies_strategic";

    // The synthetic game with specialists, with names and without, and the tech catalog (ethics and this PC's modifier list) with and without
    // the modifier list.
    static readonly VassalCatalog Files = Build(loc: false);
    static readonly VassalCatalog Game = Build(loc: true);
    static readonly TechAddonCatalog Techs = BuildTechs(log: true);
    static readonly TechAddonCatalog NoLog = BuildTechs(log: false);

    static VassalCatalog Build(bool loc, Func<MarketFixture, MarketFixture>? mods = null)
    {
        using var f = (mods ?? (x => x))(VassalFixture.GameWithSpecialists());
        return f.VassalCatalog(loc ? VassalFixture.Names() : null);
    }

    static TechAddonCatalog BuildTechs(bool log)
    {
        using var f = VassalFixture.GameWithSpecialists();
        return f.TechCatalog(null, log ? MarketFixture.LfText(VassalFixture.ModifiersLog) : null);
    }

    static SubjectType Mining(string key = "preset_faz_mining") => new(key, "Mining Concession", "Mines for the overlord.", "It digs.",
        "GFX_diplomacy_status_is_tributary", "preset_tributary",
        Contribution: [new GroupRange(Basic, 0.3, 0.75, 0.3)],
        SubjectBonuses: [new Bonus("pop_happiness", 0.1)],
        OverlordBonuses: [new Bonus("country_unity_produces_mult", 0.05)],
        Levels: new SubjectLevels("bulwark", "ethic_materialist", "ethic_spiritualist",
        [
            new SubjectLevel(Subject: [new Bonus("ship_speed_mult", 0.1)]),
            new SubjectLevel(10, [new Bonus("ship_speed_mult", 0.2)], Contribution: [new GroupRange(Basic, 0.3, 0.6)]),
            new SubjectLevel(30, Overlord: [new Bonus("country_unity_produces_mult", 0.05)]),
        ]));

    static VassalTermsSettings Settings(params SubjectType[] types) => new(Types: types);

    static IReadOnlyList<VassalIssue> Of(SubjectType type, VassalCatalog? catalog = null, TechAddonCatalog? techs = null) =>
        VassalValidator.Validate(type, Settings(type), catalog ?? Game, techs ?? Techs);

    static bool Built(SubjectType type, VassalCatalog catalog, TechAddonCatalog techs) =>
        VassalValidator.Buildable(Settings(type), catalog, techs).Types.Any(t => ReferenceEquals(t, type));

    // Exactly one error, on the field, and the type is left out, whether the game has names and this PC a modifier list or not.
    static VassalIssue AssertError(SubjectType type, string field, string message, string? group = null)
    {
        VassalIssue? first = null;
        foreach (var (catalog, techs) in new[] { (Game, Techs), (Files, NoLog) })
        {
            var error = Assert.Single(Of(type, catalog, techs), i => i.Level == TechIssueLevel.Error);
            Assert.Equal(field, error.Field);
            Assert.Contains(message, error.Message);
            Assert.Equal(group, error.Group);
            Assert.False(Built(type, catalog, techs));
            first ??= error;
        }
        return first!;
    }

    static void AssertWarning(SubjectType type, string field, string message, TechAddonCatalog? techs = null)
    {
        // Without a modifier list every modifier gets a "couldn't be checked" warning, so look for this one.
        var warning = Assert.Single(Of(type, Game, techs), i => i.Level == TechIssueLevel.Warning && i.Message.Contains(message));
        Assert.Equal(field, warning.Field);
        Assert.DoesNotContain(Of(type, Game, techs), i => i.Level == TechIssueLevel.Error);
        Assert.True(Built(type, Game, techs ?? Techs));
    }

    static SubjectType WithLevels(SubjectType t, Func<SubjectLevels, SubjectLevels> change) => t with { Levels = change(t.Levels!) };

    static SubjectType WithStep(SubjectType t, int index, Func<SubjectLevel, SubjectLevel> change) =>
        WithLevels(t, l => l with { Steps = l.Steps!.Select((s, i) => i == index ? change(s) : s).ToList() });

    [Fact]
    public void A_type_with_bonuses_and_levels_has_no_issues_and_is_built()
    {
        var type = Mining();

        Assert.Empty(Of(type));
        Assert.True(Built(type, Files, Techs));
        Assert.Empty(Of(Mining() with { SubjectBonuses = null, OverlordBonuses = null, Levels = null }));
    }

    // ---- Bonuses

    [Fact]
    public void A_bonus_without_a_modifier_is_an_error()
    {
        AssertError(Mining() with { SubjectBonuses = [new Bonus("", 1)] }, "SubjectBonuses", "A bonus has no modifier.");
        AssertError(Mining() with { OverlordBonuses = [new Bonus("", 1)] }, "OverlordBonuses", "A bonus has no modifier.");
    }

    [Theory]
    [InlineData("pop happiness")]
    [InlineData("pop-happiness")]
    [InlineData("{")]
    public void A_modifier_key_with_other_characters_is_an_error(string key)
    {
        AssertError(Mining() with { SubjectBonuses = [new Bonus(key, 1)] }, "SubjectBonuses", $"'{key}' isn't a valid modifier key.");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_bonus_value_that_is_not_finite_is_an_error(double value)
    {
        AssertError(Mining() with { OverlordBonuses = [new Bonus("pop_happiness", value)] }, "OverlordBonuses", "The value of pop_happiness isn't a number.");
    }

    [Fact]
    public void The_same_modifier_twice_in_a_list_is_an_error()
    {
        AssertError(Mining() with { SubjectBonuses = [new Bonus("pop_happiness", 0.1), new Bonus("POP_HAPPINESS", 0.2)] }, "SubjectBonuses", "pop_happiness is listed twice");
        AssertError(Mining() with { OverlordBonuses = [new Bonus("pop_happiness", 0.1), new Bonus("pop_happiness", 0.2)] }, "OverlordBonuses", "pop_happiness is listed twice");
    }

    [Fact]
    public void An_overlord_modifier_may_be_listed_for_each_subject_and_once()
    {
        var type = Mining() with { OverlordBonuses = [new Bonus("pop_happiness", 0.1), new Bonus("pop_happiness", 0.2, Once: true)] };

        Assert.Empty(Of(type));
    }

    [Fact]
    public void Subject_and_overlord_lists_may_name_the_same_modifier()
    {
        Assert.Empty(Of(Mining() with { SubjectBonuses = [new Bonus("pop_happiness", 0.1)], OverlordBonuses = [new Bonus("pop_happiness", 0.1)] }));
    }

    [Fact]
    public void Level_bonuses_are_checked_like_the_others()
    {
        AssertError(WithStep(Mining(), 0, s => s with { Subject = [new Bonus("", 1)] }), "Levels", "A bonus has no modifier.");
        AssertError(WithStep(Mining(), 1, s => s with { Overlord = [new Bonus("a b", 1)] }), "Levels", "'a b' isn't a valid modifier key.");
        AssertError(WithStep(Mining(), 2, s => s with { Subject = [new Bonus("pop_happiness", double.NaN)] }), "Levels", "The value of pop_happiness isn't a number.");
        AssertError(WithStep(Mining(), 1, s => s with { Subject = [new Bonus("pop_happiness", 1), new Bonus("pop_happiness", 2)] }), "Levels", "pop_happiness is listed twice");
    }

    [Fact]
    public void A_level_overlord_bonus_ignores_once_so_the_same_modifier_twice_is_an_error()
    {
        AssertError(WithStep(Mining(), 1, s => s with { Overlord = [new Bonus("pop_happiness", 1), new Bonus("pop_happiness", 2, Once: true)] }),
            "Levels", "pop_happiness is listed twice");
    }

    // ---- Levels

    [Fact]
    public void Levels_need_one_to_three_steps()
    {
        AssertError(WithLevels(Mining(), l => l with { Steps = null }), "Levels", "1 to 3 levels");
        AssertError(WithLevels(Mining(), l => l with { Steps = [] }), "Levels", "1 to 3 levels");
        AssertError(WithLevels(Mining(), l => l with { Steps = [.. l.Steps!, new SubjectLevel(50)] }), "Levels", "1 to 3 levels");
        Assert.Empty(Of(WithLevels(Mining(), l => l with { Steps = [l.Steps![0]] })));
    }

    [Fact]
    public void The_icon_is_one_of_the_three_specialist_icons_with_their_sprites()
    {
        AssertError(WithLevels(Mining(), l => l with { Icon = "dragon" }), "Levels", "Unknown specialist icon 'dragon'");
        AssertError(WithLevels(Mining(), l => l with { Icon = "" }), "Levels", "Unknown specialist icon ''");
        AssertError(WithLevels(Mining(), l => l with { Icon = "Bulwark" }), "Levels", "Unknown specialist icon 'Bulwark'");
        // The fixture has the Prospectorium sprite but not its large one.
        AssertError(WithLevels(Mining(), l => l with { Icon = "prospectorium" }), "Levels", "The sprites of the prospectorium icon are missing from the mod list");
        Assert.Empty(Of(WithLevels(Mining(), l => l with { Icon = "scholarium" })));
    }

    [Fact]
    public void The_liked_and_disliked_ethics_must_be_known_and_differ()
    {
        AssertError(WithLevels(Mining(), l => l with { LikedEthic = "ethic_nonsense" }), "Levels", "Unknown ethic 'ethic_nonsense'");
        AssertError(WithLevels(Mining(), l => l with { DislikedEthic = "ethic_nonsense" }), "Levels", "Unknown ethic 'ethic_nonsense'");
        // The fanatic variant is not a regular ethic.
        AssertError(WithLevels(Mining(), l => l with { LikedEthic = "ethic_fanatic_materialist" }), "Levels", "Unknown ethic 'ethic_fanatic_materialist'");
        AssertError(WithLevels(Mining(), l => l with { LikedEthic = "ethic_spiritualist" }), "Levels", "The liked and disliked ethic are the same");
        Assert.Empty(Of(WithLevels(Mining(), l => l with { LikedEthic = "", DislikedEthic = "" })));
        Assert.Empty(Of(WithLevels(Mining(), l => l with { LikedEthic = "ethic_gestalt_consciousness", DislikedEthic = "" })));
        Assert.Empty(Of(WithLevels(Mining(), l => l with { LikedEthic = "", DislikedEthic = "ethic_militarist" })));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(500.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void The_years_of_a_later_level_are_above_zero_and_at_most_500(double years)
    {
        AssertError(WithStep(Mining(), 1, s => s with { Years = years }), "Levels", "Level II: the years must be above 0 and at most 500.");
        AssertError(WithStep(Mining(), 2, s => s with { Years = years }), "Levels", "Level III: the years must be above 0 and at most 500.");
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(500.0)]
    [InlineData(12.25)]
    public void These_years_are_fine(double years)
    {
        Assert.Empty(Of(WithStep(WithStep(Mining(), 1, s => s with { Years = years }), 2, s => s with { Years = years })));
    }

    [Fact]
    public void The_years_of_level_one_are_ignored()
    {
        Assert.Empty(Of(WithStep(Mining(), 0, s => s with { Years = -3 })));
        Assert.Empty(Of(WithStep(Mining(), 0, s => s with { Years = double.NaN })));
    }

    [Fact]
    public void A_levels_range_follows_the_range_rules_and_names_its_group()
    {
        var offStep = AssertError(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.62)] }), "Contribution", "the values must be multiples of 5%", Basic);
        Assert.StartsWith("Level II: ", offStep.Message);
        var inverted = AssertError(WithStep(Mining(), 2, s => s with { Contribution = [new GroupRange(Basic, 0.7, 0.5)] }), "Contribution", "the minimum is above the maximum", Basic);
        Assert.StartsWith("Level III: ", inverted.Message);
        AssertError(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.9)] }), "Contribution", "the values must be multiples of 5%", Basic);
        AssertError(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange("resource_subsidies_nonsense", 0, 0.5)] }), "Contribution", "Unknown resource group 'resource_subsidies_nonsense'", "resource_subsidies_nonsense");
    }

    [Fact]
    public void A_levels_range_may_only_name_groups_level_one_allows()
    {
        AssertError(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Strategic, 0, 0.5)] }), "Contribution",
            "isn't one of the resource groups level I allows", Strategic);
    }

    [Fact]
    public void Level_ranges_for_a_group_level_one_gives_0_to_0_are_ignored_with_a_warning()
    {
        // Level II of the type has a range for Basic, which level I doesn't allow.
        var type = Mining() with { Contribution = [new GroupRange(Basic, 0, 0), new GroupRange(Strategic, 0, 0.5)] };

        AssertWarning(type, "Contribution", "Level II: the range for Basic is ignored because level I doesn't allow the group.");
        Assert.Equal(Basic, Assert.Single(Of(type), i => i.Message.Contains("is ignored")).Group);
        // A group level I has no range for at all is still an error.
        AssertError(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Strategic, 0, 0.5)] }), "Contribution",
            "isn't one of the resource groups level I allows", Strategic);
    }

    [Fact]
    public void The_default_of_a_levels_range_is_ignored()
    {
        Assert.Empty(Of(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.6, 0.9)] })));
        Assert.Empty(Of(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.6, 0.07)] })));
    }

    [Fact]
    public void The_range_of_level_one_in_its_own_step_is_not_checked()
    {
        Assert.Empty(Of(WithStep(Mining(), 0, s => s with { Contribution = [new GroupRange("resource_subsidies_nonsense", 9, 1)] })));
    }

    // ---- Key clashes

    [Fact]
    public void The_derived_specialist_key_must_not_exist_in_the_game()
    {
        var clash = Build(loc: true, f => f.Mod("Other mod", "common/specialist_subject_types/50_other.txt", "specialist_faz_mining = { levels = { { } } }"));

        var error = Assert.Single(Of(Mining(), clash), i => i.Level == TechIssueLevel.Error);
        Assert.Equal("Key", error.Field);
        Assert.Contains("specialist_faz_mining is already used by the specialist", error.Message);
        Assert.DoesNotContain(VassalValidator.Buildable(Settings(Mining()), clash, Techs).Types, t => t.Key == "preset_faz_mining");
        // A type without levels doesn't make a specialist.
        Assert.Empty(Of(Mining() with { Levels = null }, clash));
    }

    [Fact]
    public void The_derived_conditions_key_must_not_exist_in_the_game_when_the_type_has_bonuses()
    {
        var clash = Build(loc: true, f => f.Mod("Other mod", "common/agreement_term_values/50_other.txt", "faz_conditions_mining = { term = subject_expand }"));

        var error = Assert.Single(Of(Mining(), clash), i => i.Level == TechIssueLevel.Error);
        Assert.Equal("Key", error.Field);
        Assert.Contains("faz_conditions_mining is already used by the agreement term value", error.Message);
        Assert.Empty(Of(Mining() with { SubjectBonuses = null, OverlordBonuses = null }, clash));
    }

    [Fact]
    public void The_derived_perk_keys_must_not_exist_in_the_game_for_levels_that_have_bonuses()
    {
        var clash = Build(loc: true, f => f.Mod("Other mod", "common/specialist_subject_perks/50_other.txt", "faz_mining_1_subject = { } faz_mining_3_overlord = { } faz_mining_2_overlord = { }"));

        var errors = Of(Mining(), clash).Where(i => i.Level == TechIssueLevel.Error).ToList();
        Assert.Equal(2, errors.Count);
        Assert.All(errors, e => Assert.Equal("Key", e.Field));
        Assert.Contains(errors, e => e.Message.Contains("faz_mining_1_subject is already used by a specialist perk"));
        Assert.Contains(errors, e => e.Message.Contains("faz_mining_3_overlord is already used by a specialist perk"));
        // Level II has no overlord bonus, so that perk isn't written.
        Assert.DoesNotContain(errors, e => e.Message.Contains("faz_mining_2_overlord"));
    }

    [Fact]
    public void Derived_keys_of_two_custom_types_must_differ()
    {
        // The first one's conditions value is faz_conditions_a_1_subject, which is the second one's level I subject perk key.
        var first = Mining("preset_faz_a_1_subject") with { Levels = null };
        var second = Mining("preset_faz_conditions_a");
        var settings = Settings(first, second);

        var check = VassalValidator.Check(settings, Game, Techs);

        Assert.Contains(check.Types[0], i => i.Level == TechIssueLevel.Error && i.Field == "Key" && i.Message.Contains("another custom subject type"));
        Assert.Contains(check.Types[1], i => i.Level == TechIssueLevel.Error && i.Field == "Key" && i.Message.Contains("another custom subject type"));
        Assert.Empty(VassalValidator.Buildable(settings, Game, Techs).Types);
    }

    // ---- Changes to the game's specialist types

    static TypeEdit Edit(string type = "preset_bulwark", params LevelRanges[] levels) =>
        new(type, [new GroupRange(Basic, -0.3, 0.6, 0.1)], levels);

    static IReadOnlyList<VassalIssue> Of(TypeEdit edit, VassalCatalog? catalog = null) =>
        VassalValidator.Validate(edit, new VassalTermsSettings(BaseTypeEdits: [edit]), catalog ?? Game, Techs);

    static void AssertError(TypeEdit edit, string message, string? group = null)
    {
        foreach (var catalog in new[] { Game, Files })
        {
            var error = Assert.Single(Of(edit, catalog), i => i.Level == TechIssueLevel.Error);
            Assert.Equal("Levels", error.Field);
            Assert.Contains(message, error.Message);
            Assert.Equal(group, error.Group);
            Assert.DoesNotContain(VassalValidator.Buildable(new VassalTermsSettings(BaseTypeEdits: [edit]), catalog, Techs).TypeEdits, e => ReferenceEquals(e, edit));
        }
    }

    [Fact]
    public void A_specialists_levels_may_have_their_own_ranges()
    {
        var edit = Edit("preset_bulwark", new LevelRanges(2, [new GroupRange(Basic, -0.45, 0.45)]), new LevelRanges(3, [new GroupRange(Basic, -0.6, 0.3)]));

        Assert.Empty(Of(edit));
        Assert.Contains(edit, VassalValidator.Buildable(new VassalTermsSettings(BaseTypeEdits: [edit]), Files, Techs).TypeEdits);
        Assert.Empty(Of(Edit("preset_scholarium", new LevelRanges(2, [new GroupRange(Basic, -0.45, 0.45)]))));
        Assert.Empty(Of(Edit("preset_bulwark", new LevelRanges(3, []))));
    }

    // A level entry with a range (one without counts as none: see A_level_entry_without_ranges_counts_as_none).
    static LevelRanges At(int level) => new(level, [new GroupRange(Basic, -0.3, 0.6)]);

    [Fact]
    public void Levels_on_a_preset_without_a_specialist_are_an_error()
    {
        AssertError(Edit("preset_vassal", At(2)), "has no specialist");
        AssertError(Edit("preset_plain", At(2)), "has no specialist");
        // The specialist exists as a term value, but no specialist type defines its levels.
        AssertError(Edit("preset_guard", At(2)), "has no specialist");
    }

    [Fact]
    public void A_level_entry_without_ranges_counts_as_none()
    {
        Assert.Empty(Of(Edit("preset_vassal", new LevelRanges(2, []))));
        Assert.Empty(Of(Edit("preset_bulwark", new LevelRanges(4, []), new LevelRanges(2, []), new LevelRanges(2, []))));
        Assert.Empty(Of(Edit("preset_scholarium", new LevelRanges(3, []))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(-2)]
    public void A_level_must_be_two_or_three(int level)
    {
        AssertError(Edit("preset_bulwark", At(level)), $"Level {level} isn't 2 or 3");
    }

    [Fact]
    public void A_level_above_the_specialists_level_count_is_an_error()
    {
        AssertError(Edit("preset_scholarium", At(3)), "Level 3 is above the 2 levels of specialist_scholarium");
    }

    [Fact]
    public void A_level_listed_twice_is_an_error()
    {
        AssertError(Edit("preset_bulwark", At(2), At(2)), "Level 2 is listed twice");
    }

    [Fact]
    public void A_type_changes_level_ranges_follow_the_range_rules()
    {
        var error = Assert.Single(Of(Edit("preset_bulwark", new LevelRanges(2, [new GroupRange(Basic, -0.45, 0.47)]))), i => i.Level == TechIssueLevel.Error);
        Assert.Equal(("Contribution", Basic), (error.Field, error.Group));
        Assert.StartsWith("Level 2: Basic: the values must be multiples of 5%", error.Message);
        Assert.Contains("minimum is above the maximum", Assert.Single(Of(Edit("preset_bulwark", new LevelRanges(3, [new GroupRange(Basic, 0.5, 0.2)]))), i => i.Level == TechIssueLevel.Error).Message);
        Assert.Contains("Unknown resource group 'resource_subsidies_nonsense'",
            Assert.Single(Of(Edit("preset_bulwark", new LevelRanges(3, [new GroupRange("resource_subsidies_nonsense", 0, 0.1)]))), i => i.Level == TechIssueLevel.Error).Message);
        // The default of a level's range is ignored.
        Assert.Empty(Of(Edit("preset_bulwark", new LevelRanges(2, [new GroupRange(Basic, -0.45, 0.45, 0.9)]))));
    }

    [Fact]
    public void A_levels_range_for_a_custom_group_left_out_is_an_error()
    {
        var broken = new ResourceGroup("resource_subsidies_faz_broken", "", ["sr_zro"]);
        var edit = Edit("preset_bulwark", new LevelRanges(2, [new GroupRange("resource_subsidies_faz_broken", 0, 0.5)]));

        var check = VassalValidator.Check(new VassalTermsSettings(BaseTypeEdits: [edit], Groups: [broken]), Game, Techs);

        Assert.Contains(check.TypeEdits[0], i => i.Level == TechIssueLevel.Error && i.Group == "resource_subsidies_faz_broken" && i.Message.Contains("isn't added itself"));
    }

    [Fact]
    public void The_every_tier_warning_shows_only_without_levels()
    {
        var plain = new TypeEdit("preset_bulwark", [new GroupRange("resource_subsidies_tiers", -0.5, -0.1, -0.3)]);
        var levelled = plain with { Levels = [new LevelRanges(2, [new GroupRange("resource_subsidies_tiers", -0.6, -0.2)])] };

        Assert.Contains("your range applies at every specialist tier", Assert.Single(Of(plain), i => i.Level == TechIssueLevel.Warning).Message);
        Assert.DoesNotContain(Of(levelled), i => i.Message.Contains("every specialist tier"));
    }

    [Fact]
    public void A_level_entry_without_a_level_one_entry_for_the_group_is_fine_and_keeps_the_games_range()
    {
        var edit = new TypeEdit("preset_bulwark", [], [new LevelRanges(2, [new GroupRange("resource_subsidies_tiers", -0.6, -0.4)])]);

        Assert.Empty(Of(edit));
    }

    [Fact]
    public void A_type_changes_starting_value_outside_a_later_levels_range_is_a_warning()
    {
        // The game's level II range is -0.45; level III is the edit's.
        var edit = new TypeEdit("preset_bulwark", [new GroupRange("resource_subsidies_tiers", -0.5, -0.1, -0.1)],
            [new LevelRanges(3, [new GroupRange("resource_subsidies_tiers", -0.7, -0.4)])]);

        var warnings = Of(edit).Where(i => i.Level == TechIssueLevel.Warning).ToList();

        Assert.Equal(["At level 2 the starting value -10% is outside the allowed range.", "At level 3 the starting value -10% is outside the allowed range."],
            warnings.Select(w => w.Message));
        Assert.All(warnings, w => Assert.Equal(("Contribution", "resource_subsidies_tiers"), (w.Field, w.Group)));
        // Without level entries there is no such warning.
        Assert.DoesNotContain(Of(edit with { Levels = null }), i => i.Message.StartsWith("At level"));
    }

    [Fact]
    public void The_games_own_starting_value_outside_a_later_levels_range_is_no_warning()
    {
        // The game's own Bulwark data: it starts at -30% in "tiers" (level II: -45%, level III: -60% to -30%) and at 0 in "or tiers" (level II:
        // 30% to 75%, level III: 10% to 75%), as the editor stores it for groups the user didn't touch.
        const string tiers = "resource_subsidies_tiers", orTiers = "resource_subsidies_or_tiers";
        var game = new TypeEdit("preset_bulwark", [new GroupRange(tiers, -0.3, -0.3, -0.3), new GroupRange(orTiers, -0.75, 0.75, 0)],
            [
                new LevelRanges(2, [new GroupRange(tiers, -0.45, -0.45), new GroupRange(orTiers, 0.3, 0.75)]),
                new LevelRanges(3, [new GroupRange(tiers, -0.6, -0.3), new GroupRange(orTiers, 0.1, 0.75)]),
            ]);
        static List<string> Warnings(TypeEdit edit) =>
            Of(edit).Where(i => i.Message.StartsWith("At level")).Select(i => i.Group + ": " + i.Message).ToList();

        Assert.Empty(Warnings(game));
        // The game's range where the edit has no entry for the level counts the same, in the game's order or not (level III of "tiers" is
        // written -30% to -60%).
        Assert.Empty(Warnings(game with { Levels = [new LevelRanges(2, [new GroupRange(orTiers, 0.3, 0.75)])] }));

        // Another starting value warns at each level it is outside, ...
        var otherStart = game with { Contribution = [new GroupRange(tiers, -0.5, -0.1, -0.2), game.Contribution[1]] };
        Assert.Equal([tiers + ": At level 2 the starting value -20% is outside the allowed range.", tiers + ": At level 3 the starting value -20% is outside the allowed range."],
            Warnings(otherStart));
        // ... and so does another range at a level, only at that level; a level I range of its own with the game's start doesn't matter.
        var otherRange = game with
        {
            Contribution = [new GroupRange(tiers, -0.5, -0.1, -0.3), game.Contribution[1]],
            Levels = [new LevelRanges(2, [new GroupRange(tiers, -0.5, -0.4), new GroupRange(orTiers, 0.3, 0.6)]), game.Levels![1]],
        };
        Assert.Equal([tiers + ": At level 2 the starting value -30% is outside the allowed range.", orTiers + ": At level 2 the starting value 0% is outside the allowed range."],
            Warnings(otherRange));
    }

    [Fact]
    public void The_starting_value_is_checked_against_the_games_range_whichever_end_it_writes_first()
    {
        // The game writes level III of "tiers" for Bulwark as -30% to -60%: -40% is within it, but not within level II's -45%.
        const string tiers = "resource_subsidies_tiers";
        var edit = new TypeEdit("preset_bulwark", [new GroupRange(tiers, -0.5, -0.1, -0.4)], [new LevelRanges(2, [new GroupRange(Basic, -0.3, 0.6)])]);

        Assert.Equal(["At level 2 the starting value -40% is outside the allowed range."], Of(edit).Where(i => i.Message.StartsWith("At level")).Select(i => i.Message));
    }

    // ---- Warnings

    [Fact]
    public void An_unknown_modifier_is_a_warning_worded_as_for_techs()
    {
        AssertWarning(Mining() with { SubjectBonuses = [new Bonus("no_such_modifier", 1)] }, "SubjectBonuses", "no_such_modifier was not found in this PC's modifier list (modifiers.log).");
        AssertWarning(Mining() with { OverlordBonuses = [new Bonus("no_such_modifier", 1)] }, "OverlordBonuses", "no_such_modifier couldn't be checked: this PC has no modifier list (modifiers.log).", NoLog);
        AssertWarning(WithStep(Mining(), 1, s => s with { Subject = [new Bonus("no_such_modifier", 1)] }), "Levels", "no_such_modifier was not found");
    }

    [Fact]
    public void A_modifier_that_may_not_apply_to_an_empire_is_a_warning()
    {
        AssertWarning(Mining() with { SubjectBonuses = [new Bonus("federation_cohesion_add", 1)] }, "SubjectBonuses", "federation_cohesion_add (Federations) may not apply to an empire.");
        // Without a modifier list the category isn't known.
        Assert.DoesNotContain(Of(Mining() with { SubjectBonuses = [new Bonus("federation_cohesion_add", 1)] }, Game, NoLog), i => i.Message.Contains("may not apply"));
    }

    [Fact]
    public void A_bonus_of_zero_is_a_warning()
    {
        AssertWarning(Mining() with { OverlordBonuses = [new Bonus("pop_happiness", 0)] }, "OverlordBonuses", "pop_happiness is 0, so it changes nothing.");
        AssertWarning(Mining() with { OverlordBonuses = [new Bonus("pop_happiness", 0.00001)] }, "OverlordBonuses", "pop_happiness is 0, so it changes nothing.");
        AssertWarning(WithStep(Mining(), 2, s => s with { Overlord = [new Bonus("pop_happiness", 0)] }), "Levels", "pop_happiness is 0");
    }

    [Fact]
    public void Warnings_do_not_depend_on_the_game_having_names_and_never_change_the_build()
    {
        var type = Mining() with { SubjectBonuses = [new Bonus("no_such_modifier", 0)] };

        Assert.Equal(2, Of(type).Count(i => i.Level == TechIssueLevel.Warning));
        Assert.True(Built(type, Files, NoLog));
        Assert.True(Built(type, Game, Techs));
    }

    [Fact]
    public void A_starting_value_outside_a_later_levels_range_is_a_warning()
    {
        var type = WithStep(WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Basic, 0.4, 0.6)] }),
            2, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.6)] });

        var warning = Assert.Single(Of(type), i => i.Level == TechIssueLevel.Warning);
        Assert.Equal(("Contribution", Basic), (warning.Field, warning.Group));
        Assert.Equal("At level 2 the starting value 30% is outside the allowed range.", warning.Message);
        Assert.True(Built(type, Files, Techs));
    }

    [Fact]
    public void A_later_level_inheriting_the_range_warns_for_each_level_it_applies_to()
    {
        // Level III has no entry of its own, so it takes level II's range and the same value is outside it too.
        var type = WithStep(Mining(), 1, s => s with { Contribution = [new GroupRange(Basic, 0.4, 0.6)] });
        var messages = Of(type).Where(i => i.Level == TechIssueLevel.Warning).Select(i => i.Message).ToList();

        Assert.Equal(["At level 2 the starting value 30% is outside the allowed range.", "At level 3 the starting value 30% is outside the allowed range."], messages);
        // Only level III is outside.
        var third = WithStep(Mining(), 2, s => s with { Contribution = [new GroupRange(Basic, 0.5, 0.75)] });
        Assert.Equal(["At level 3 the starting value 30% is outside the allowed range."], Of(third).Where(i => i.Level == TechIssueLevel.Warning).Select(i => i.Message));
    }

    [Fact]
    public void Levels_without_any_level_bonuses_are_a_warning()
    {
        var type = WithLevels(Mining(), l => l with { Steps = [new SubjectLevel(), new SubjectLevel(10), new SubjectLevel(30, [], [])] });

        AssertWarning(type, "Levels", "no bonuses");
        // One level with a bonus is enough, and the type's own bonuses don't count.
        Assert.Empty(Of(WithStep(type, 2, s => s with { Overlord = [new Bonus("pop_happiness", 1)] })));
    }

    [Fact]
    public void A_type_with_errors_gets_no_level_warnings_that_depend_on_them()
    {
        var type = WithLevels(Mining(), l => l with { Steps = null });

        Assert.DoesNotContain(Of(type), i => i.Level == TechIssueLevel.Warning);
    }

    [Fact]
    public void Errors_come_before_warnings()
    {
        var type = Mining() with { SubjectBonuses = [new Bonus("no_such_modifier", 0), new Bonus("a b", 1)] };

        var issues = Of(type);

        Assert.Equal(TechIssueLevel.Error, issues[0].Level);
        Assert.Equal(TechIssueLevel.Warning, issues[^1].Level);
    }
}
