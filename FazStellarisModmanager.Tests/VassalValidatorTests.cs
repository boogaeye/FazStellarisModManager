using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class VassalValidatorTests
{
    // The synthetic game as Apply reads it (no localisation) and with names, plus another mod's preset_faz_ preset and resource_subsidies_faz_
    // value, whose keys custom ones can't reuse.
    static readonly VassalCatalog Files = Build(loc: false);
    static readonly VassalCatalog Game = Build(loc: true);

    static VassalCatalog Build(bool loc)
    {
        using var f = VassalFixture.Game()
            .Mod("Other mod", "common/agreement_presets/50_other.txt", "preset_faz_taken = { hidden = yes }")
            .Mod("Other mod", "common/agreement_term_values/50_other.txt", "resource_subsidies_faz_taken = { term = joins_overlord_wars }");
        return f.VassalCatalog(loc ? VassalFixture.Names() : null);
    }

    const string Basic = "resource_subsidies_basic";

    static SubjectType Type(string key = "preset_faz_mining") => new(key, "Mining Concession", "Mines for the overlord.", "It digs.",
        "GFX_diplomacy_status_is_tributary", "preset_tributary",
        Terms: new Dictionary<string, string> { ["subject_expand"] = "subject_can_expand", ["joins_overlord_wars"] = "joins_overlord_wars_none" },
        Contribution: [new GroupRange(Basic, 0.3, 0.75, 0.3)],
        RequirementsFrom: "preset_tributary");

    static ResourceGroup Group(string key = "resource_subsidies_faz_rare") =>
        new(key, "Rare", ["sr_dark_matter", "sr_zro"], Weight: 2, BaseMax: 0.25, ShownFor: ["preset_faz_mining", "preset_vassal"]);

    static TypeEdit TypeChange(string type = "preset_vassal") => new(type, [new GroupRange(Basic, -0.3, 0.6, 0.1)]);

    static GroupEdit GroupChange(string group = "resource_subsidies_strategic") => new(group, ["volatile_motes", "exotic_gases"], 1.25);

    static VassalTermsSettings Settings(SubjectType[]? types = null, ResourceGroup[]? groups = null, TypeEdit[]? typeEdits = null, GroupEdit[]? groupEdits = null) =>
        new(Types: types, Groups: groups, BaseTypeEdits: typeEdits, BaseGroupEdits: groupEdits);

    // The valid examples together: each depends on the others (the type uses the group, the group is shown for the type).
    static VassalTermsSettings Valid() => Settings([Type()], [Group()], [TypeChange()], [GroupChange()]);

    static IReadOnlyList<VassalIssue> Issues(VassalTermsSettings s, object item, VassalCatalog? catalog = null) => item switch
    {
        SubjectType t => VassalValidator.Validate(t, s, catalog ?? Game, TechAddonCatalog.Empty),
        ResourceGroup g => VassalValidator.Validate(g, s, catalog ?? Game, TechAddonCatalog.Empty),
        TypeEdit e => VassalValidator.Validate(e, s, catalog ?? Game, TechAddonCatalog.Empty),
        GroupEdit e => VassalValidator.Validate(e, s, catalog ?? Game, TechAddonCatalog.Empty),
        _ => throw new ArgumentException("Not a vassal settings item.", nameof(item)),
    };

    static bool Built(VassalTermsSettings s, object item, VassalCatalog catalog)
    {
        var build = VassalValidator.Buildable(s, catalog, TechAddonCatalog.Empty);
        return item switch
        {
            SubjectType t => build.Types.Any(x => ReferenceEquals(x, t)),
            ResourceGroup g => build.Groups.Any(x => ReferenceEquals(x, g)),
            TypeEdit e => build.TypeEdits.Any(x => ReferenceEquals(x, e)),
            GroupEdit e => build.GroupEdits.Any(x => ReferenceEquals(x, e)),
            _ => false,
        };
    }

    // Exactly one error, on the field, and the item is left out of the build, with or without localisation.
    static void AssertError(VassalTermsSettings s, object item, string field, string message)
    {
        foreach (var catalog in new[] { Game, Files })
        {
            var error = Assert.Single(Issues(s, item, catalog), i => i.Level == TechIssueLevel.Error);
            Assert.Equal(field, error.Field);
            Assert.Contains(message, error.Message);
            Assert.False(Built(s, item, catalog));
        }
    }

    static VassalIssue Warning(VassalTermsSettings s, object item)
    {
        var warning = Assert.Single(Issues(s, item));
        Assert.Equal(TechIssueLevel.Warning, warning.Level);
        Assert.True(Built(s, item, Files));
        return warning;
    }

    // The issues of a changed copy of the valid type or group, in place of the original.
    static IReadOnlyList<VassalIssue> Of(SubjectType type) => Issues(Valid() with { Types = [type] }, type);

    static IReadOnlyList<VassalIssue> Of(ResourceGroup group) => Issues(Valid() with { Groups = [group] }, group);

    static void AssertTypeError(SubjectType type, string field, string message) => AssertError(Valid() with { Types = [type] }, type, field, message);

    static void AssertGroupError(ResourceGroup group, string field, string message) => AssertError(Valid() with { Groups = [group] }, group, field, message);

    [Fact]
    public void The_valid_examples_have_no_issues_and_are_built()
    {
        var s = Valid();

        Assert.Empty(Issues(s, s.Types![0]));
        Assert.Empty(Issues(s, s.Groups![0]));
        Assert.Empty(Issues(s, s.BaseTypeEdits![0]));
        Assert.Empty(Issues(s, s.BaseGroupEdits![0]));
        var build = VassalValidator.Buildable(s, Files, TechAddonCatalog.Empty);
        Assert.Equal(s.Types, build.Types);
        Assert.Equal(s.Groups, build.Groups);
        Assert.Equal(s.BaseTypeEdits, build.TypeEdits);
        Assert.Equal(s.BaseGroupEdits, build.GroupEdits);
    }

    [Fact]
    public void The_forced_hidden_terms_are_the_plain_ones()
    {
        Assert.Equal([new PresetTerm("specialist_type", "specialist_none"), new PresetTerm("subject_loyalty", "subject_loyalty_effects"),
            new PresetTerm("protectorate", "subject_is_not_protectorate")], VassalValidator.ForcedTerms);
    }

    // ---- Keys

    [Fact]
    public void An_empty_key_is_an_error()
    {
        AssertTypeError(Type(""), "Key", "empty");
        AssertGroupError(Group(""), "Key", "empty");
    }

    [Theory]
    [InlineData("preset_faz_Mining")]
    [InlineData("preset_faz_min ing")]
    [InlineData("preset_faz_min-ing")]
    [InlineData("preset_faz_{")]
    public void A_key_with_other_characters_is_an_error(string key) => AssertTypeError(Type(key), "Key", "lower-case letters, digits and _");

    [Fact]
    public void A_key_without_its_prefix_is_an_error()
    {
        AssertTypeError(Type("faz_mining"), "Key", "start with preset_faz_");
        AssertGroupError(Group("faz_rare"), "Key", "start with resource_subsidies_faz_");
    }

    [Fact]
    public void A_key_of_an_existing_preset_or_term_value_is_an_error()
    {
        AssertTypeError(Type("preset_faz_taken"), "Key", "already used");
        AssertGroupError(Group("resource_subsidies_faz_taken"), "Key", "already used");
    }

    [Fact]
    public void A_key_used_twice_is_an_error_for_both()
    {
        var first = Type();
        var second = Type() with { Name = "Second" };
        var s = Valid() with { Types = [first, second] };

        AssertError(s, first, "Key", "Another custom subject type");
        AssertError(s, second, "Key", "Another custom subject type");

        var a = Group();
        var b = Group() with { Name = "Other", Resources = ["nanites"] };
        var g = Valid() with { Groups = [a, b] };
        AssertError(g, b, "Key", "Another custom resource group");
        Assert.Contains(Issues(g, a), i => i.Field == "Key" && i.Level == TechIssueLevel.Error);
    }

    // ---- Names and icons

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void An_empty_name_is_an_error(string name)
    {
        AssertTypeError(Type() with { Name = name }, "Name", "name is empty");
        AssertGroupError(Group() with { Name = name }, "Name", "name is empty");
    }

    [Fact]
    public void An_icon_that_isnt_a_subject_sprite_is_an_error()
    {
        AssertTypeError(Type() with { Icon = "" }, "Icon", "No icon");
        AssertTypeError(Type() with { Icon = "GFX_missing" }, "Icon", "GFX_missing");
        AssertTypeError(Type() with { Icon = "GFX_diplomacy_has_vassal" }, "Icon", "GFX_diplomacy_has_vassal");
        Assert.Empty(Of(Type() with { Icon = "GFX_diplomacy_specialist_subject_guard" }));
    }

    // ---- Terms

    static SubjectType WithTerm(string term, string value) => Type() with { Terms = new Dictionary<string, string> { [term] = value } };

    [Fact]
    public void An_unknown_term_or_value_is_an_error()
    {
        AssertTypeError(WithTerm("subject_dreams", "subject_can_expand"), "Terms", "subject_dreams");
        AssertTypeError(WithTerm("subject_expand", "subject_can_fly"), "Terms", "subject_can_fly");
    }

    [Fact]
    public void A_value_of_another_term_is_an_error() =>
        AssertTypeError(WithTerm("subject_expand", "joins_overlord_wars_all"), "Terms", "joins_overlord_wars");

    [Fact]
    public void A_locked_value_is_an_error() => AssertTypeError(WithTerm("subject_expand", "subject_expand_guarded"), "Terms", "subject_expand_guarded");

    [Theory]
    [InlineData("specialist_type", "specialist_none")]
    [InlineData("specialist_type", "specialist_guard")]
    [InlineData("protectorate", "subject_is_not_protectorate")]
    [InlineData("subject_loyalty", "subject_loyalty_effects")]
    public void A_hidden_term_is_an_error(string term, string value) => AssertTypeError(WithTerm(term, value), "Terms", "hidden");

    [Fact]
    public void Contribution_as_a_term_is_an_error() => AssertTypeError(WithTerm("resource_subsidies", Basic), "Terms", "contribution");

    [Fact]
    public void Visible_terms_with_their_own_values_are_valid()
    {
        Assert.Empty(Of(WithTerm("SUBJECT_EXPAND", "subject_cannot_expand")));
        Assert.Empty(Of(WithTerm("subject_holdings_limit", "subject_holdings_limit_1")));
        Assert.Empty(Of(Type() with { Terms = null }));
    }

    // ---- Contribution ranges

    static SubjectType WithRange(GroupRange range) => Type() with { Contribution = [range] };

    [Fact]
    public void A_range_for_an_unknown_group_is_an_error()
    {
        AssertTypeError(WithRange(new GroupRange("resource_subsidies_dreams", 0, 0.5)), "Contribution", "resource_subsidies_dreams");
        Assert.Equal("resource_subsidies_dreams", Of(WithRange(new GroupRange("resource_subsidies_dreams", 0, 0.5)))[0].Group);
    }

    [Fact]
    public void A_range_for_a_custom_group_that_is_left_out_is_an_error()
    {
        var broken = Group() with { Name = "" };
        var type = WithRange(new GroupRange("resource_subsidies_faz_rare", 0, 0.5));

        AssertError(Settings([type], [broken]), type, "Contribution", "isn't added itself");
        Assert.Empty(Issues(Settings([type], [Group()]), type));
    }

    [Fact]
    public void A_minimum_above_the_maximum_is_an_error() => AssertTypeError(WithRange(new GroupRange(Basic, 0.5, 0.25, 0.25)), "Contribution", "minimum is above the maximum");

    [Theory]
    [InlineData(-0.8, 0.5, 0)]
    [InlineData(0, 0.8, 0)]
    [InlineData(0, 0.33, 0)]
    [InlineData(0.01, 0.5, 0.1)]
    [InlineData(0, 0.5, 0.12)]
    [InlineData(double.NaN, 0.5, 0)]
    [InlineData(0, double.PositiveInfinity, 0)]
    public void A_value_outside_75_percent_or_off_the_5_percent_steps_is_an_error(double min, double max, double value) =>
        AssertTypeError(WithRange(new GroupRange(Basic, min, max, value)), "Contribution", "multiples of 5%");

    [Theory]
    [InlineData(0.6)]
    [InlineData(-0.05)]
    public void A_default_outside_the_range_is_an_error(double value) =>
        AssertTypeError(WithRange(new GroupRange(Basic, 0, 0.5, value)), "Contribution", "default is outside the range");

    [Theory]
    [InlineData(-0.75, 0.75, -0.75)]
    [InlineData(0.15, 0.15, 0.15)]
    [InlineData(-0.35, 0.65, 0.3)]
    public void Ranges_on_the_5_percent_steps_within_75_percent_are_valid(double min, double max, double value) =>
        Assert.Empty(Of(WithRange(new GroupRange(Basic, min, max, value))));

    // ---- References

    [Fact]
    public void Requirements_from_an_unknown_preset_are_an_error()
    {
        AssertTypeError(Type() with { RequirementsFrom = "preset_dreams" }, "RequirementsFrom", "preset_dreams");
        AssertTypeError(Type() with { RequirementsFrom = "preset_faz_mining" }, "RequirementsFrom", "preset_faz_mining");
        Assert.Empty(Of(Type() with { RequirementsFrom = "" }));
        Assert.Empty(Of(Type() with { RequirementsFrom = "preset_vassal_ai" }));
    }

    [Fact]
    public void Shown_for_an_unknown_type_is_an_error()
    {
        AssertGroupError(Group() with { ShownFor = ["preset_vassal", "preset_dreams"] }, "ShownFor", "preset_dreams");
        // A custom type counts even when it is left out itself; Faz Addons only names the ones it builds.
        var broken = Type() with { Name = "" };
        var group = Group();
        Assert.Empty(Issues(Settings([broken], [group]), group));
        Assert.Empty(Of(Group() with { ShownFor = null }));
    }

    [Fact]
    public void A_type_edit_for_an_unknown_preset_is_an_error()
    {
        var edit = TypeChange("preset_dreams");
        AssertError(Valid() with { BaseTypeEdits = [edit] }, edit, "Type", "preset_dreams");
        var custom = TypeChange("preset_faz_mining");
        AssertError(Valid() with { BaseTypeEdits = [custom] }, custom, "Type", "preset_faz_mining");
    }

    [Fact]
    public void A_group_edit_for_an_unknown_group_is_an_error()
    {
        var edit = new GroupEdit("resource_subsidies_dreams", Weight: 2);
        AssertError(Valid() with { BaseGroupEdits = [edit] }, edit, "Group", "resource_subsidies_dreams");
        var custom = new GroupEdit("resource_subsidies_faz_rare", Weight: 2);
        AssertError(Valid() with { BaseGroupEdits = [custom] }, custom, "Group", "resource_subsidies_faz_rare");
    }

    [Fact]
    public void Two_edits_of_the_same_built_in_type_or_group_are_errors()
    {
        var first = TypeChange();
        var second = TypeChange("PRESET_VASSAL");
        AssertError(Valid() with { BaseTypeEdits = [first, second] }, second, "Type", "changed twice");

        var a = new GroupEdit(Basic, Weight: 1);
        var b = new GroupEdit(Basic, Weight: 2);
        AssertError(Valid() with { BaseGroupEdits = [a, b] }, a, "Group", "changed twice");
    }

    [Fact]
    public void A_type_edit_with_a_bad_range_is_an_error()
    {
        var edit = new TypeEdit("preset_vassal", [new GroupRange(Basic, 0.5, 0.25)]);
        AssertError(Valid() with { BaseTypeEdits = [edit] }, edit, "Contribution", "minimum is above the maximum");
    }

    [Fact]
    public void A_type_edit_using_a_custom_group_that_is_left_out_is_an_error()
    {
        var edit = new TypeEdit("preset_vassal", [new GroupRange("resource_subsidies_faz_rare", 0, 0.25)]);

        AssertError(Settings([Type()], [Group() with { Resources = ["influence"] }], [edit]), edit, "Contribution", "isn't added itself");
        Assert.Empty(Issues(Settings([Type()], [Group()], [edit]), edit));
    }

    // ---- Groups

    [Fact]
    public void An_unknown_resource_is_an_error()
    {
        AssertGroupError(Group() with { Resources = ["sr_zro", "influence"] }, "Resources", "influence");
        var edit = new GroupEdit(Basic, ["energy", "influence"]);
        AssertError(Valid() with { BaseGroupEdits = [edit] }, edit, "Resources", "influence");
    }

    [Fact]
    public void A_resource_of_a_built_in_group_is_an_error_in_a_custom_group() =>
        AssertGroupError(Group() with { Resources = ["sr_zro", "minerals"] }, "Resources", "minerals");

    [Fact]
    public void A_resource_in_two_custom_groups_is_an_error_for_both()
    {
        var a = Group();
        var b = new ResourceGroup("resource_subsidies_faz_more", "More", ["nanites", "sr_zro"]);
        var s = Valid() with { Groups = [a, b] };

        AssertError(s, a, "Resources", "sr_zro");
        AssertError(s, b, "Resources", "sr_zro");
    }

    [Fact]
    public void A_resource_taken_out_of_its_built_in_group_can_go_to_another()
    {
        var takeOut = new GroupEdit(Basic, ["energy", "food"]);
        var custom = Group() with { Resources = ["minerals"], ShownFor = null };
        var moveIn = new GroupEdit("resource_subsidies_advanced", ["alloys", "consumer_goods", "food"]);
        var basicWithout = new GroupEdit(Basic, ["energy", "minerals"]);

        Assert.Empty(Issues(Settings(groups: [custom], groupEdits: [takeOut]), custom));
        Assert.Empty(Issues(Settings(groupEdits: [basicWithout, moveIn]), moveIn));
        AssertError(Settings(groupEdits: [moveIn]), moveIn, "Resources", "food");
    }

    [Fact]
    public void A_resource_stays_in_its_group_when_the_edit_taking_it_out_is_left_out()
    {
        var takeOut = new GroupEdit(Basic, ["energy", "food", "influence"]);
        var custom = Group() with { Resources = ["minerals"], ShownFor = null };
        var s = Settings(groups: [custom], groupEdits: [takeOut]);

        AssertError(s, custom, "Resources", "minerals");
        Assert.Contains("left out", Issues(s, custom).Single().Message);
        Assert.Equal("Resources", Assert.Single(Issues(s, takeOut)).Field);
    }

    [Fact]
    public void Resources_the_game_already_puts_in_two_groups_are_nobodys_error()
    {
        using var f = VassalFixture.Game()
            .Mod("Mod A", "common/agreement_term_values/zz_moda.txt", "resource_subsidies_moda = { term = resource_subsidies resources = { minerals nanites } }");
        var catalog = f.VassalCatalog();
        var edit = new GroupEdit(Basic, ["minerals", "food"], 2);

        Assert.Empty(Issues(Settings(groupEdits: [edit]), edit, catalog));
        Assert.Contains(Issues(Settings(groupEdits: [new GroupEdit(Basic, ["energy", "nanites"])]), new GroupEdit(Basic, ["energy", "nanites"]), catalog),
            i => i.Level == TechIssueLevel.Error && i.Message.Contains("nanites"));
    }

    [Fact]
    public void A_value_weight_that_isnt_a_number_is_an_error()
    {
        AssertGroupError(Group() with { Weight = double.NaN }, "Weight", "number");
        var edit = new GroupEdit(Basic, Weight: double.PositiveInfinity);
        AssertError(Valid() with { BaseGroupEdits = [edit] }, edit, "Weight", "number");
    }

    [Fact]
    public void A_custom_groups_own_range_follows_the_range_rules()
    {
        AssertGroupError(Group() with { BaseMin = 0.5, BaseMax = 0.25 }, "BaseMin", "minimum is above the maximum");
        AssertGroupError(Group() with { BaseMin = -0.9 }, "BaseMin", "multiples of 5%");
        AssertGroupError(Group() with { BaseMax = 0.33 }, "BaseMax", "multiples of 5%");
        Assert.Empty(Of(Group() with { BaseMin = -0.75, BaseMax = 0.75 }));
    }

    // ---- Warnings

    [Fact]
    public void A_group_without_resources_is_a_warning()
    {
        var group = Group() with { Resources = [] };
        Assert.Equal("Resources", Warning(Valid() with { Groups = [group] }, group).Field);
        var edit = new GroupEdit(Basic, []);
        Assert.Contains("no resources", Warning(Valid() with { BaseGroupEdits = [edit] }, edit).Message);
        Assert.Empty(Issues(Valid(), new GroupEdit(Basic, Weight: 2)));
    }

    [Fact]
    public void A_type_without_any_allowed_group_is_a_warning()
    {
        var type = Type() with { Contribution = null };
        Assert.Equal("Contribution", Warning(Valid() with { Types = [type] }, type).Field);
    }

    [Fact]
    public void A_type_edit_of_a_tier_dependent_range_is_a_warning()
    {
        var edit = new TypeEdit("preset_guard", [new GroupRange(Basic, -0.75, -0.3, -0.3), new GroupRange("resource_subsidies_strategic", 0, 0.5)]);

        var warning = Warning(Valid() with { BaseTypeEdits = [edit] }, edit);

        Assert.Equal(("Contribution", Basic), (warning.Field, warning.Group));
        Assert.Contains("every specialist tier", warning.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_value_weight_of_0_or_less_is_a_warning(double weight)
    {
        var group = Group() with { Weight = weight };
        Assert.Equal("Weight", Warning(Valid() with { Groups = [group] }, group).Field);
        var edit = new GroupEdit(Basic, Weight: weight);
        Assert.Equal("Weight", Warning(Valid() with { BaseGroupEdits = [edit] }, edit).Field);
    }

    // ---- Together

    [Fact]
    public void Errors_come_before_warnings_and_every_problem_is_listed()
    {
        var type = Type("faz") with { Name = "", Icon = "GFX_missing", Contribution = null };

        var issues = Issues(Valid() with { Types = [type] }, type);

        Assert.Equal(["Key", "Name", "Icon", "Contribution"], issues.Select(i => i.Field));
        Assert.Equal([TechIssueLevel.Error, TechIssueLevel.Error, TechIssueLevel.Error, TechIssueLevel.Warning], issues.Select(i => i.Level));
    }

    [Fact]
    public void Buildable_keeps_the_settings_order_and_ignores_warnings()
    {
        var first = Type() with { Contribution = null };
        var broken = Type("preset_faz_broken") with { Icon = "" };
        var third = Type("preset_faz_third");
        var emptyGroup = Group("resource_subsidies_faz_empty") with { Resources = [], Weight = 0 };
        var badGroup = Group("resource_subsidies_faz_bad") with { Resources = ["influence"] };

        var build = VassalValidator.Buildable(Settings([first, broken, third], [badGroup, emptyGroup, Group()], [TypeChange("preset_dreams"), TypeChange()],
            [GroupChange(), new GroupEdit(Basic, ["minerals", "alloys"])]), Files, TechAddonCatalog.Empty);

        Assert.Equal([first, third], build.Types);
        Assert.Equal([emptyGroup, Group()], build.Groups);
        Assert.Equal([TypeChange()], build.TypeEdits);
        Assert.Equal([GroupChange()], build.GroupEdits);
        Assert.True(VassalValidator.Buildable(new VassalTermsSettings(), Files, TechAddonCatalog.Empty).IsEmpty);
        Assert.False(build.IsEmpty);
    }

    [Fact]
    public void Errors_do_not_depend_on_localisation()
    {
        var s = Settings(
            [Type(), Type("preset_faz_taken"), Type("preset_faz_other") with { Terms = new Dictionary<string, string> { ["subject_expand"] = "subject_expand_guarded" } }],
            [Group(), Group("resource_subsidies_faz_more") with { Resources = ["energy"] }],
            [TypeChange(), TypeChange("preset_guard")],
            [GroupChange(), new GroupEdit(Basic, ["minerals"])]);

        var withNames = VassalValidator.Buildable(s, Game, TechAddonCatalog.Empty);
        var withoutNames = VassalValidator.Buildable(s, Files, TechAddonCatalog.Empty);

        Assert.Equal(["preset_faz_mining"], withNames.Types.Select(t => t.Key));
        Assert.Equal(withNames.Types, withoutNames.Types);
        Assert.Equal(withNames.Groups, withoutNames.Groups);
        Assert.Equal(withNames.TypeEdits, withoutNames.TypeEdits);
        Assert.Equal(withNames.GroupEdits, withoutNames.GroupEdits);
        Assert.Equal(VassalValidator.Check(s, Game, TechAddonCatalog.Empty).Types.Select(i => i.Count(x => x.Level == TechIssueLevel.Error)),
            VassalValidator.Check(s, Files, TechAddonCatalog.Empty).Types.Select(i => i.Count(x => x.Level == TechIssueLevel.Error)));
    }

    [Fact]
    public void Check_lists_every_items_issues_in_settings_order()
    {
        var s = Settings([Type(), Type("faz")], [Group() with { Resources = [] }], [TypeChange("preset_dreams")], [GroupChange()]);

        var check = VassalValidator.Check(s, Game, TechAddonCatalog.Empty);

        Assert.Equal([0, 1], check.Types.Select(i => i.Count));
        Assert.Equal("Resources", Assert.Single(check.Groups[0]).Field);
        Assert.Equal("Type", Assert.Single(check.TypeEdits[0]).Field);
        Assert.Empty(check.GroupEdits[0]);
    }

    [Fact]
    public void An_item_not_in_the_settings_is_checked_against_all_of_them()
    {
        var edited = Type() with { Name = "Edited" };

        Assert.Contains(VassalValidator.Validate(edited, Valid(), Game, TechAddonCatalog.Empty), i => i.Field == "Key" && i.Level == TechIssueLevel.Error);
        Assert.Empty(VassalValidator.Validate(edited, Valid() with { Types = [Type("preset_faz_other")] }, Game, TechAddonCatalog.Empty));
        Assert.Empty(VassalValidator.Validate(Group() with { Name = "Edited" }, Settings(types: [Type()]), Game, TechAddonCatalog.Empty));
    }
}
