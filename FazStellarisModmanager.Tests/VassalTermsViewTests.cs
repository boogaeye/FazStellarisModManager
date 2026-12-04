using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class VassalTermsViewTests
{
    // The synthetic game with names, plus a mod with a preset_faz_ preset and resource_subsidies_faz_ value (keys custom ones can't reuse), a
    // megacorp preset, one that only excludes megacorps, and a second "Vassal".
    static readonly VassalCatalog Game = Build();

    const string Basic = "resource_subsidies_basic";
    const string Advanced = "resource_subsidies_advanced";
    const string Strategic = "resource_subsidies_strategic";
    const string Unity = "resource_subsidies_unity";
    const string Rare = "resource_subsidies_faz_rare";

    static VassalCatalog Build()
    {
        using var f = VassalFixture.Game()
            .Mod("Other mod", "common/agreement_presets/50_other.txt", """
                preset_faz_taken = { hidden = yes }
                preset_corp = { potential = { from = { is_megacorp = yes } } }
                preset_no_corp = { potential = { NOR = { is_megacorp = yes } OR = { is_megacorp = yes always = no } } }
                preset_vassal_two = { }
                """)
            .Mod("Other mod", "common/agreement_term_values/50_other.txt", "resource_subsidies_faz_taken = { term = joins_overlord_wars }");
        var names = VassalFixture.Names();
        names.AddText(MarketFixture.LfText("""
            l_english:
             preset_vassal_two:0 "Vassal"
             preset_corp:0 "Branch Office"
            """));
        return f.VassalCatalog(names);
    }

    static PresetInfo Preset(string key) => Game.FindPreset(key)!;

    static ResourceGroup RareGroup(double baseMax = 0.25, IReadOnlyList<string>? shownFor = null) =>
        new(Rare, "Rare", ["sr_zro", "sr_dark_matter"], Weight: 2, BaseMax: baseMax, ShownFor: shownFor);

    static SubjectType Mining(string key = "preset_faz_mining_concession") => new(key, "Mining Concession", "Mines.", "It digs.",
        "GFX_diplomacy_status_is_tributary", "preset_tributary",
        Contribution: [new GroupRange(Basic, 0.3, 0.75, 0.3), new GroupRange(Rare, 0, 0.5, 0.25)], RequirementsFrom: "preset_tributary");

    static AddonSettings With(VassalTermsSettings vassal) => new(Enabled: true, VassalTerms: vassal);

    // A type's terms as "term=value" in key order.
    static string TermsText(SubjectType t) =>
        string.Join(" ", (t.Terms ?? new Dictionary<string, string>()).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));

    static void AssertRange(GroupRange actual, string group, double min, double max, double @default)
    {
        Assert.Equal(group, actual.Group);
        Assert.Equal(min, actual.Min, 6);
        Assert.Equal(max, actual.Max, 6);
        Assert.Equal(@default, actual.Default, 6);
    }

    // ---- Keys ----

    [Fact]
    public void Keys_are_generated_from_names_with_prefixes_and_fallbacks()
    {
        Assert.Equal("preset_faz_mining_concession", VassalTermsView.TypeKeyFor("Mining Concession"));
        Assert.Equal("preset_faz_subject_type", VassalTermsView.TypeKeyFor("!!!"));
        Assert.Equal("resource_subsidies_faz_rare", VassalTermsView.GroupKeyFor("Rare"));
        Assert.Equal("resource_subsidies_faz_group", VassalTermsView.GroupKeyFor(""));
    }

    [Theory]
    [InlineData("preset_faz_mining", true)]
    [InlineData("preset_faz_mining_2", true)]
    [InlineData("preset_faz_mining_12", true)]
    [InlineData("preset_faz_mining_1", false)]
    [InlineData("preset_faz_mining_02", false)]
    [InlineData("preset_faz_mine", false)]
    public void A_key_is_automatic_while_it_is_the_generated_one_or_numbered(string key, bool auto) =>
        Assert.Equal(auto, VassalTermsView.IsAutoTypeKey(key, "Mining"));

    [Fact]
    public void Unique_keys_skip_presets_term_values_and_other_custom_items()
    {
        var settings = new VassalTermsSettings(Types: [Mining("preset_faz_taken_2")], Groups: [RareGroup() with { Key = "resource_subsidies_faz_taken_2" }]);

        Assert.Equal("preset_faz_taken_3", VassalTermsView.UniqueKey("preset_faz_taken", settings, Game));
        Assert.Equal("preset_faz_taken_2", VassalTermsView.UniqueKey("preset_faz_taken", settings, Game, exceptType: 0));
        Assert.Equal("resource_subsidies_faz_taken_3", VassalTermsView.UniqueKey("resource_subsidies_faz_taken", settings, Game));
        Assert.Equal("preset_vassal_3", VassalTermsView.UniqueKey("preset_vassal", settings with { Types = [Mining("preset_vassal_2")] }, Game));
        Assert.Equal("preset_faz_free", VassalTermsView.UniqueKey("preset_faz_free", settings, Game));
    }

    // ---- New and copied types ----

    [Fact]
    public void A_type_copied_from_a_built_in_one_takes_its_visible_terms_ranges_defaults_and_requirements()
    {
        var t = VassalTermsView.NewType(new VassalTermsSettings(), Game, Preset("preset_tributary"));

        Assert.Equal("Copy of Tributary", t.Name);
        Assert.Equal("preset_faz_copy_of_tributary", t.Key);
        Assert.Equal("GFX_diplomacy_status_is_tributary", t.Icon);
        Assert.Equal("preset_tributary", t.CopiedFrom);
        Assert.Equal("preset_tributary", t.RequirementsFrom);
        Assert.Equal("subject_expand=subject_can_expand", TermsText(t));
        // Unity is locked to another preset, so a new type never sees it.
        Assert.Equal([Basic, Advanced, Strategic], t.Contribution!.Select(r => r.Group));
        AssertRange(t.Contribution![0], Basic, 0.3, 0.75, 0.3);
        AssertRange(t.Contribution![1], Advanced, 0, 0.75, 0);
        AssertRange(t.Contribution![2], Strategic, -0.75, 0.75, 0);
        Assert.True(t.PlayersCanPick);
        Assert.False(t.AiProposes);
        Assert.Equal(90, t.OverlordWeight);
        Assert.Equal(VassalTermsView.DefaultWeight, t.SubjectWeight);
        Assert.DoesNotContain(VassalValidator.Validate(t, new VassalTermsSettings(Types: [t]), Game, TechAddonCatalog.Empty), i => i.Level == TechIssueLevel.Error);
    }

    [Fact]
    public void A_copy_leaves_out_hidden_terms_and_takes_texts_weights_and_the_specialist_icon()
    {
        var vassal = VassalTermsView.NewType(new VassalTermsSettings(), Game, Preset("preset_vassal"));
        Assert.Equal("joins_overlord_wars=joins_overlord_wars_all subject_expand=subject_can_expand", TermsText(vassal));
        Assert.Equal("A subject with few rights.", vassal.Description); // the localisation drops colour codes
        Assert.Equal("Little self-rule.", vassal.Flavor);
        Assert.Equal((100, 25), (vassal.OverlordWeight, vassal.SubjectWeight));
        AssertRange(vassal.Contribution![0], Basic, -0.45, 0.45, 0);
        AssertRange(vassal.Contribution![1], Advanced, -0.3, 0.75, 0);

        var guard = VassalTermsView.NewType(new VassalTermsSettings(), Game, Preset("preset_guard"));
        Assert.Null(guard.Terms); // only the hidden specialist term
        Assert.Equal("GFX_diplomacy_specialist_subject_guard", guard.Icon);
        AssertRange(guard.Contribution![0], Basic, -0.75, -0.3, -0.3);
    }

    [Fact]
    public void A_copy_takes_the_built_in_types_changed_ranges_and_the_custom_groups_it_would_see()
    {
        var limited = RareGroup() with { Key = "resource_subsidies_faz_vassals", Name = "Vassals only", Resources = ["nanites"], ShownFor = ["preset_vassal"] };
        var broken = RareGroup() with { Key = "resource_subsidies_faz_broken", Name = "Broken", Resources = ["no_such_resource"] };
        var settings = new VassalTermsSettings(
            Groups: [RareGroup(), limited, broken],
            BaseTypeEdits: [new TypeEdit("preset_vassal", [new GroupRange(Basic, -0.2, 0.3, 0.1)])]);

        var t = VassalTermsView.NewType(settings, Game, Preset("preset_vassal"));

        Assert.Equal([Basic, Advanced, Strategic, Rare], t.Contribution!.Select(r => r.Group));
        AssertRange(t.Contribution![0], Basic, -0.2, 0.3, 0.1);
        AssertRange(t.Contribution![3], Rare, 0, 0.25, 0);
    }

    [Fact]
    public void A_blank_type_has_the_default_icon_and_no_terms()
    {
        var t = VassalTermsView.NewType(new VassalTermsSettings(Types: [Mining("preset_faz_new_subject_type")]), Game, null);

        Assert.Equal(VassalTermsView.NewTypeName, t.Name);
        Assert.Equal("preset_faz_new_subject_type_2", t.Key);
        Assert.Equal("GFX_diplomacy_status_is_protectorate", t.Icon); // the first status sprite by name
        Assert.Null(t.Terms);
        Assert.Null(t.Contribution);
        Assert.Equal("", t.RequirementsFrom);
    }

    [Fact]
    public void A_copy_of_a_custom_type_keeps_everything_but_its_name_key_and_origin()
    {
        var source = Mining() with { Terms = new Dictionary<string, string> { ["subject_expand"] = "subject_cannot_expand" }, AiProposes = false, OverlordWeight = 60 };
        var settings = new VassalTermsSettings(Types: [source]);

        var copy = VassalTermsView.CopyType(settings, Game, source);

        Assert.Equal("Copy of Mining Concession", copy.Name);
        Assert.Equal("preset_faz_copy_of_mining_concession", copy.Key);
        Assert.Equal(source.Key, copy.CopiedFrom);
        Assert.Equal("preset_tributary", copy.RequirementsFrom);
        Assert.Equal(source with { Key = copy.Key, Name = copy.Name, CopiedFrom = copy.CopiedFrom }, copy);
        Assert.NotSame(source.Contribution, copy.Contribution);
    }

    [Fact]
    public void Terms_are_set_replaced_and_removed()
    {
        var t = VassalTermsView.SetTerm(Mining(), "subject_expand", "subject_can_expand");
        t = VassalTermsView.SetTerm(t, "SUBJECT_EXPAND", "subject_cannot_expand");
        Assert.Equal("SUBJECT_EXPAND=subject_cannot_expand", TermsText(t));
        Assert.Equal("subject_cannot_expand", VassalTermsView.TermValue(t, "subject_expand"));
        Assert.Null(VassalTermsView.SetTerm(t, "subject_expand", "").Terms);
    }

    [Fact]
    public void Term_choices_are_the_visible_discrete_terms_without_locked_values()
    {
        var choices = VassalTermsView.TermChoices(Game);

        Assert.Equal(["subject_expand", "joins_overlord_wars", "subject_holdings_limit"], choices.Select(c => c.Term.Key));
        Assert.Equal(["subject_can_expand", "subject_cannot_expand"], choices[0].Values.Select(v => v.Key));
    }

    // ---- Ranges ----

    [Theory]
    [InlineData(0.33, 0.35)]
    [InlineData(0.3 + 1e-12, 0.3)]
    [InlineData(0.8, 0.75)]
    [InlineData(-1, -0.75)]
    [InlineData(-0.024, 0)]
    [InlineData(double.NaN, 0)]
    public void Snapping_keeps_values_on_the_5_percent_steps_within_the_limits(double value, double snapped)
    {
        var result = VassalTermsView.Snap(value);
        Assert.Equal(snapped, result);
        Assert.False(double.IsNegative(result) && result == 0);
    }

    [Fact]
    public void Moving_a_handle_pushes_the_other_and_keeps_the_default_within()
    {
        var r = new GroupRange(Basic, 0.1, 0.4, 0.3);

        AssertRange(VassalTermsView.WithMin(r, 0.52), Basic, 0.5, 0.5, 0.5);
        AssertRange(VassalTermsView.WithMin(r, -0.2), Basic, -0.2, 0.4, 0.3);
        AssertRange(VassalTermsView.WithMax(r, 0.2), Basic, 0.1, 0.2, 0.2);
        AssertRange(VassalTermsView.WithMax(r, -0.9), Basic, -0.75, -0.75, -0.75);
        AssertRange(VassalTermsView.WithDefault(r, 0.6), Basic, 0.1, 0.4, 0.4);
        AssertRange(VassalTermsView.WithDefault(r, 0.21), Basic, 0.1, 0.4, 0.2);
        AssertRange(VassalTermsView.Range(Basic, 0.6, 0.3), Basic, 0.3, 0.6, 0.3);
        Assert.Equal(0.3, VassalTermsView.FromPercent(31));
        Assert.Equal(-45, VassalTermsView.ToPercent(-0.45));
    }

    [Fact]
    public void Custom_rows_show_each_group_with_the_entry_or_what_the_type_gets_without_one()
    {
        var type = Mining() with { Contribution = [new GroupRange(Basic, 0.3, 0.75, 0.3), new GroupRange("resource_subsidies_faz_gone", 0, 0.1)] };
        var settings = new VassalTermsSettings(Types: [type], Groups: [RareGroup()]);

        var rows = VassalTermsView.CustomRows(type, settings, Game);

        Assert.Equal([Basic, Advanced, Strategic, Unity, Rare, "resource_subsidies_faz_gone"], rows.Select(r => r.Group.Key));
        Assert.True(rows[0].Allowed);
        Assert.False(rows[1].Allowed); // a built-in group without an entry isn't allowed
        Assert.Null(rows[1].Entry);
        Assert.False(rows[3].Offered); // locked to another preset
        AssertRange(rows[4].Shown, Rare, 0, 0.25, 0); // a custom group's base
        Assert.True(rows[4].Allowed);
        Assert.False(rows[5].Group.Known);
        Assert.Equal("Basic", rows[0].Group.Name);
        Assert.Equal(["energy", "minerals", "food"], rows[0].Group.Resources);
    }

    [Fact]
    public void Allowing_and_disallowing_a_group()
    {
        var type = Mining() with { Contribution = null };
        var basic = VassalTermsView.CustomRows(type, new VassalTermsSettings(), Game)[0].Group;
        var rare = VassalTermsView.CustomRows(type, new VassalTermsSettings(Groups: [RareGroup()]), Game)[4].Group;
        var closedRare = VassalTermsView.CustomRows(type, new VassalTermsSettings(Groups: [RareGroup(baseMax: 0)]), Game)[4].Group;

        var allowed = VassalTermsView.SetAllowed(type, basic, true);
        AssertRange(Assert.Single(allowed.Contribution!), Basic, -0.75, 0.75, 0);
        Assert.Null(VassalTermsView.SetAllowed(allowed, basic, false).Contribution);
        // A custom group whose base allows it needs 0 to 0 to be not allowed; with a closed base, no entry does.
        AssertRange(Assert.Single(VassalTermsView.SetAllowed(type, rare, false).Contribution!), Rare, 0, 0, 0);
        Assert.Null(VassalTermsView.SetAllowed(VassalTermsView.SetAllowed(type, closedRare, true), closedRare, false).Contribution);
        // Editing a custom group without an entry starts from its base.
        AssertRange(Assert.Single(VassalTermsView.EditRange(type, rare, r => VassalTermsView.WithDefault(r, 0.2)).Contribution!), Rare, 0, 0.25, 0.2);
    }

    // ---- Built-in types ----

    [Fact]
    public void Built_in_rows_show_the_games_range_default_and_tiers()
    {
        var rows = VassalTermsView.BuiltInRows(Preset("preset_vassal"), new VassalTermsSettings(Groups: [RareGroup()]), Game);
        AssertRange(rows[0].Game!, Basic, -0.45, 0.45, 0);
        Assert.False(rows[0].Tiered);
        Assert.True(rows[1].Tiered);
        AssertRange(rows[4].Shown, Rare, 0, 0.25, 0);

        var guard = VassalTermsView.BuiltInRows(Preset("preset_guard"), new VassalTermsSettings(), Game);
        AssertRange(guard[0].Game!, Basic, -0.75, -0.3, -0.3);
        Assert.True(guard[0].Tiered);
        var purger = VassalTermsView.BuiltInRows(Preset("preset_tributary"), new VassalTermsSettings(), Game);
        Assert.False(purger[3].Offered);
    }

    [Fact]
    public void Editing_a_built_in_range_makes_the_change_and_returning_to_the_game_drops_it()
    {
        var s = With(new VassalTermsSettings());

        s = VassalTermsView.EditTypeRange(s, Game, "preset_tributary", Basic, r => VassalTermsView.WithMax(r, 0.6));
        var edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        Assert.Equal("preset_tributary", edit.Type);
        AssertRange(Assert.Single(edit.Contribution), Basic, 0.3, 0.6, 0.3);

        s = VassalTermsView.EditTypeRange(s, Game, "preset_tributary", Advanced, r => VassalTermsView.WithDefault(r, 0.1));
        Assert.Equal(2, s.VassalTerms!.BaseTypeEdits![0].Contribution.Count);

        s = VassalTermsView.EditTypeRange(s, Game, "preset_tributary", Basic, r => VassalTermsView.WithMax(r, 0.75));
        AssertRange(Assert.Single(s.VassalTerms!.BaseTypeEdits![0].Contribution), Advanced, 0, 0.75, 0.1);

        s = VassalTermsView.ResetTypeRange(s, "preset_tributary", Advanced);
        Assert.Null(s.VassalTerms!.BaseTypeEdits);
        Assert.Same(s, VassalTermsView.ResetTypeRange(s, "preset_tributary", Advanced));
        Assert.Same(s, VassalTermsView.EditTypeRange(s, Game, "preset_unknown", Basic, r => r));
    }

    // ---- Resources ----

    [Fact]
    public void A_resource_is_in_the_group_that_has_it_once_every_change_is_made()
    {
        var s = With(new VassalTermsSettings(Groups: [RareGroup()]));
        Assert.Equal("Basic", VassalTermsView.GroupOf("energy", s.VassalTerms!, Game));
        Assert.Equal("Rare", VassalTermsView.GroupOf("sr_zro", s.VassalTerms!, Game));
        Assert.Null(VassalTermsView.GroupOf("sr_zro", s.VassalTerms!, Game, except: Rare));
        Assert.Null(VassalTermsView.GroupOf("nanites", s.VassalTerms!, Game));

        s = VassalTermsView.RemoveBuiltInResource(s, Game, Basic, "energy");
        Assert.Equal(new GroupEdit(Basic, ["minerals", "food"]), Assert.Single(s.VassalTerms!.BaseGroupEdits!));
        Assert.Null(VassalTermsView.GroupOf("energy", s.VassalTerms!, Game));

        s = VassalTermsView.EditGroup(s, 0, g => VassalTermsView.AddResource(g, "energy"));
        Assert.Equal("Rare", VassalTermsView.GroupOf("energy", s.VassalTerms!, Game));

        // Back to the game's resources (in another order): the change goes.
        s = VassalTermsView.AddBuiltInResource(s, Game, Basic, "energy");
        Assert.Null(s.VassalTerms!.BaseGroupEdits);
    }

    [Fact]
    public void The_resource_picker_offers_free_resources_first_and_names_the_group_of_the_others()
    {
        var settings = new VassalTermsSettings(Groups: [RareGroup()]);

        var all = VassalTermsView.SearchResources(settings, Game, null, Rare, ["sr_zro", "sr_dark_matter"], "");
        Assert.Equal(["sr_living_metal", "nanites", "energy"], all.Items.Take(3).Select(c => c.Key));
        Assert.Null(all.Items[0].InGroup);
        Assert.Equal("Basic", all.Items[2].InGroup);
        Assert.DoesNotContain(all.Items, c => c.Key == "sr_zro");
        Assert.Equal(11, all.Total);

        var found = VassalTermsView.SearchResources(settings, Game, null, Basic, ["energy", "minerals", "food"], "zro");
        Assert.Equal("Rare", Assert.Single(found.Items).InGroup);
        Assert.Equal(2, VassalTermsView.SearchResources(settings, Game, null, Rare, [], "", max: 2).Items.Count);
    }

    [Fact]
    public void A_built_in_weight_equal_to_the_games_changes_nothing()
    {
        var s = With(new VassalTermsSettings());
        Assert.Null(VassalTermsView.SetBuiltInWeight(s, Game, Strategic, 1.5).VassalTerms!.BaseGroupEdits);

        s = VassalTermsView.SetBuiltInWeight(s, Game, Strategic, 2);
        Assert.Equal(new GroupEdit(Strategic, Weight: 2), Assert.Single(s.VassalTerms!.BaseGroupEdits!));
        Assert.Null(VassalTermsView.ResetGroupEdit(s, Strategic).VassalTerms!.BaseGroupEdits);
    }

    // ---- Custom groups and references ----

    [Fact]
    public void A_new_group_is_empty_and_closed_with_a_unique_key()
    {
        var g = VassalTermsView.NewGroup(new VassalTermsSettings(Groups: [RareGroup() with { Key = "resource_subsidies_faz_new_resource_group" }]), Game);

        Assert.Equal(new ResourceGroup("resource_subsidies_faz_new_resource_group_2", VassalTermsView.NewGroupName, []), g);
        Assert.Equal(GroupBaseRange.NotAllowed, VassalTermsView.BaseRange(g));
    }

    [Fact]
    public void Renaming_a_type_moves_its_generated_key_and_the_groups_shown_for_follow()
    {
        var type = Mining(VassalTermsView.TypeKeyFor(VassalTermsView.NewTypeName)) with { Name = VassalTermsView.NewTypeName };
        var s = With(new VassalTermsSettings(Types: [type], Groups: [RareGroup(shownFor: [type.Key, "preset_vassal"])]));

        s = VassalTermsView.RenameType(s, 0, "Mining Charter", Game);
        Assert.Equal("preset_faz_mining_charter", s.VassalTerms!.Types![0].Key);
        Assert.Equal(["preset_faz_mining_charter", "preset_vassal"], s.VassalTerms.Groups![0].ShownFor);

        // A key edited by hand stays when renaming.
        s = VassalTermsView.SetTypeKey(s, 0, "preset_faz_charter", Game);
        s = VassalTermsView.RenameType(s, 0, "Something Else", Game);
        Assert.Equal("preset_faz_charter", s.VassalTerms!.Types![0].Key);
        Assert.Equal(["preset_faz_charter", "preset_vassal"], s.VassalTerms.Groups![0].ShownFor);
    }

    [Fact]
    public void A_custom_key_passing_through_a_game_presets_key_leaves_its_references_alone()
    {
        var s = With(new VassalTermsSettings(Types: [Mining("preset_vassal")], Groups: [RareGroup(shownFor: ["preset_vassal"])]));

        s = VassalTermsView.SetTypeKey(s, 0, "preset_vassal_x", Game);

        Assert.Equal(["preset_vassal"], s.VassalTerms!.Groups![0].ShownFor);
    }

    [Fact]
    public void Removing_a_type_takes_it_out_of_shown_for_unless_it_was_the_only_one()
    {
        var s = With(new VassalTermsSettings(Types: [Mining()],
            Groups: [RareGroup(shownFor: ["preset_faz_mining_concession", "preset_vassal"]), RareGroup(shownFor: ["preset_faz_mining_concession"]) with { Key = "resource_subsidies_faz_b" }]));

        s = VassalTermsView.RemoveType(s, 0, Game);

        Assert.Null(s.VassalTerms!.Types);
        Assert.Equal(["preset_vassal"], s.VassalTerms.Groups![0].ShownFor);
        Assert.Equal(["preset_faz_mining_concession"], s.VassalTerms.Groups![1].ShownFor);
    }

    [Fact]
    public void Renaming_or_removing_a_group_updates_the_ranges_that_name_it()
    {
        var s = With(new VassalTermsSettings(Types: [Mining()], Groups: [RareGroup()],
            BaseTypeEdits: [new TypeEdit("preset_vassal", [new GroupRange(Rare, 0, 0.5)]), new TypeEdit("preset_tributary", [new GroupRange(Basic, 0.3, 0.5, 0.3), new GroupRange(Rare, 0, 0.1)])]));

        s = VassalTermsView.RenameGroup(s, 0, "Exotic", Game);
        Assert.Equal("resource_subsidies_faz_exotic", s.VassalTerms!.Groups![0].Key);
        Assert.Equal([Basic, "resource_subsidies_faz_exotic"], s.VassalTerms.Types![0].Contribution!.Select(r => r.Group));
        Assert.Equal("resource_subsidies_faz_exotic", s.VassalTerms.BaseTypeEdits![0].Contribution[0].Group);

        s = VassalTermsView.RemoveGroup(s, 0, Game);
        Assert.Null(s.VassalTerms!.Groups);
        Assert.Equal([Basic], s.VassalTerms.Types![0].Contribution!.Select(r => r.Group));
        Assert.Equal("preset_tributary", Assert.Single(s.VassalTerms.BaseTypeEdits!).Type);
        Assert.Equal([Basic], s.VassalTerms.BaseTypeEdits![0].Contribution.Select(r => r.Group));
    }

    [Fact]
    public void Shown_for_and_the_base_range_of_a_custom_group()
    {
        var g = VassalTermsView.AddShownFor(RareGroup(), "preset_vassal");
        Assert.Same(g, VassalTermsView.AddShownFor(g, "PRESET_VASSAL"));
        Assert.Null(VassalTermsView.RemoveShownFor(g, "preset_vassal").ShownFor);

        var settings = new VassalTermsSettings(Types: [Mining()]);
        var choices = VassalTermsView.ShownForChoices(g, settings, Game);
        Assert.DoesNotContain(choices, c => c.Key == "preset_vassal");
        Assert.Contains(choices, c => c is { Key: "preset_faz_mining_concession", Label: "Mining Concession", Custom: true });
        Assert.Contains(choices, c => c is { Key: "preset_tributary", Label: "Tributary", Custom: false });

        Assert.Equal(GroupBaseRange.Custom, VassalTermsView.BaseRange(g));
        var full = VassalTermsView.WithBaseRange(g, GroupBaseRange.Full);
        Assert.Equal((-0.75, 0.75), (full.BaseMin, full.BaseMax));
        Assert.Equal(GroupBaseRange.Full, VassalTermsView.BaseRange(full));
        var custom = VassalTermsView.WithBase(g, 0.32, -0.12);
        Assert.Equal((-0.1, 0.3), (custom.BaseMin, custom.BaseMax));
        Assert.Equal((0.0, 0.0), (VassalTermsView.WithBaseRange(full, GroupBaseRange.NotAllowed).BaseMin, VassalTermsView.WithBaseRange(full, GroupBaseRange.NotAllowed).BaseMax));
    }

    [Fact]
    public void Requirement_choices_list_the_shown_types_the_current_one_and_anyone()
    {
        var choices = VassalTermsView.RequirementChoices("preset_tributary", Game);
        Assert.Equal("Same as Tributary", choices.Single(c => c.Key == "preset_tributary").Label);
        Assert.Equal(("", "Anyone"), (choices[^1].Key, choices[^1].Label));
        Assert.DoesNotContain(choices, c => c.Key == "preset_release");

        Assert.Contains(VassalTermsView.RequirementChoices("preset_release", Game), c => c.Key == "preset_release");
        Assert.Contains(VassalTermsView.RequirementChoices("preset_gone", Game), c => c.Label == "Unknown: preset_gone");
    }

    // ---- Display ----

    [Fact]
    public void Notes_and_labels()
    {
        Assert.Equal("base game", VassalTermsView.PresetNote(Preset("preset_vassal")));
        Assert.Equal("base game · specialist", VassalTermsView.PresetNote(Preset("preset_guard")));
        Assert.Equal("Other mod · megacorps", VassalTermsView.PresetNote(Preset("preset_corp")));
        Assert.Equal("Other mod", VassalTermsView.PresetNote(Preset("preset_no_corp")));
        Assert.Equal("Vassal (preset_vassal)", VassalTermsView.PresetLabel(Preset("preset_vassal"), Game));
        Assert.Equal("Tributary", VassalTermsView.PresetLabel(Preset("preset_tributary"), Game));

        Assert.Equal(["preset_purger"], VassalTermsView.LockedTo(Game.FindGroup(Unity)!));
        Assert.Empty(VassalTermsView.LockedTo(Game.FindGroup(Basic)!));
        Assert.Equal("base game · preset_purger only", VassalTermsView.GroupNote(Game.FindGroup(Unity)!, Game));
        Assert.Equal("base game", VassalTermsView.GroupNote(Game.FindGroup(Basic)!, Game));

        var settings = new VassalTermsSettings(Types: [Mining()]);
        Assert.Equal("custom · from Tributary", VassalTermsView.CustomNote(Mining(), settings, Game));
        Assert.Equal("custom · from Mining Concession", VassalTermsView.CustomNote(Mining("preset_faz_b") with { CopiedFrom = "preset_faz_mining_concession" }, settings, Game));
        Assert.Equal("custom", VassalTermsView.CustomNote(Mining() with { CopiedFrom = "" }, settings, Game));
    }

    [Fact]
    public void The_addon_list_summarises_custom_items_and_changes()
    {
        Assert.Equal("No changes", VassalTermsView.Summary(null));
        Assert.Equal("No changes", VassalTermsView.Summary(new VassalTermsSettings()));
        Assert.Equal("2 types · 1 group", VassalTermsView.Summary(new VassalTermsSettings(Types: [Mining(), Mining("preset_faz_b")], Groups: [RareGroup()])));
        Assert.Equal("1 type · 3 changes", VassalTermsView.Summary(new VassalTermsSettings(Types: [Mining()],
            BaseTypeEdits: [new TypeEdit("preset_vassal", [])], BaseGroupEdits: [new GroupEdit(Basic), new GroupEdit(Advanced)])));
        Assert.Equal("1 change", VassalTermsView.Summary(new VassalTermsSettings(BaseGroupEdits: [new GroupEdit(Basic)])));
    }

    // ---- Bonuses and levels ----

    // The synthetic game with specialists: preset_bulwark (three levels) and preset_scholarium (two), and the groups or_tiers (the game's range
    // at level I is -75% … +75%, at II +30% … +75%, at III +10% … +75%) and tiers (Bulwark starts at -30%).
    static readonly VassalCatalog Specialists = BuildSpecialists();

    const string OrTiers = "resource_subsidies_or_tiers";
    const string Tiers = "resource_subsidies_tiers";

    static VassalCatalog BuildSpecialists()
    {
        using var f = VassalFixture.GameWithSpecialists();
        return f.VassalCatalog(VassalFixture.Names());
    }

    static SubjectType Specialist() => VassalTermsView.SetLevels(Mining(), true);

    static VassalGroupRef GroupOf(SubjectType type, VassalTermsSettings settings, string group) =>
        VassalTermsView.CustomRows(type, settings, Game).Single(r => r.Group.Key == group).Group;

    static ContributionRow BulwarkRow(VassalTermsSettings settings, string group) =>
        VassalTermsView.BuiltInRows(Specialists.FindPreset("preset_bulwark")!, settings, Specialists).Single(r => r.Group.Key == group);

    static IReadOnlyList<LevelCell> BulwarkCells(VassalTermsSettings settings, string group) =>
        VassalTermsView.BuiltInLevelCells(Specialists.FindPreset("preset_bulwark")!, BulwarkRow(settings, group), settings, Specialists);

    [Fact]
    public void Turning_levels_on_gives_the_games_three_levels_and_off_takes_them_away()
    {
        var on = Specialist();

        Assert.Equal(new SubjectLevels("bulwark", Steps: [new SubjectLevel(), new SubjectLevel(10), new SubjectLevel(30)]), on.Levels);
        Assert.Same(on, VassalTermsView.SetLevels(on, true));
        Assert.Null(VassalTermsView.SetLevels(on, false).Levels);
        Assert.Equal(3, VassalTermsView.LevelCount(on));
        Assert.Equal(0, VassalTermsView.LevelCount(Mining()));
        var leveled = VassalTermsView.SetLevels(Mining() with { Contribution = [new GroupRange(Basic, 0.3, 0.75, 0.3)] }, true);
        Assert.DoesNotContain(VassalValidator.Validate(leveled, new VassalTermsSettings(Types: [leveled]), Specialists, TechAddonCatalog.Empty),
            i => i.Level == TechIssueLevel.Error);
    }

    [Fact]
    public void Turning_levels_off_loses_data_only_when_a_level_has_bonuses_or_ranges_of_its_own()
    {
        var on = Specialist();

        Assert.False(VassalTermsView.HasLevelData(on));
        Assert.False(VassalTermsView.HasLevelData(Mining()));
        Assert.False(VassalTermsView.HasLevelData(VassalTermsView.EditLevels(on, l => l with { Icon = "scholarium", LikedEthic = "ethic_materialist" })));
        Assert.False(VassalTermsView.HasLevelData(VassalTermsView.EditStep(on, 2, s => s with { Years = 50 })));
        Assert.True(VassalTermsView.HasLevelData(VassalTermsView.EditBonuses(on, 1, overlord: false, b => VassalTermsView.AddBonus(b, "pop_happiness"))));
        Assert.True(VassalTermsView.HasLevelData(VassalTermsView.EditBonuses(on, 3, overlord: true, b => VassalTermsView.AddBonus(b, "pop_happiness"))));
        Assert.True(VassalTermsView.HasLevelData(VassalTermsView.EditStep(on, 3, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.6)] })));
    }

    [Fact]
    public void The_number_of_levels_adds_levels_with_the_games_years_and_drops_the_last_ones()
    {
        var withBonus = VassalTermsView.EditBonuses(Specialist(), 1, overlord: false, b => VassalTermsView.AddBonus(b, "pop_happiness"));

        var one = VassalTermsView.SetLevelCount(withBonus, 1);
        Assert.Equal([0.0], one.Levels!.Steps!.Select(s => s.Years));
        Assert.Equal(withBonus.Levels!.Steps![0], one.Levels.Steps![0]);
        Assert.Equal([0.0, 10.0], VassalTermsView.SetLevelCount(one, 2).Levels!.Steps!.Select(s => s.Years));
        Assert.Equal([0.0, 10.0, 30.0], VassalTermsView.SetLevelCount(one, 9).Levels!.Steps!.Select(s => s.Years));
        Assert.Equal(1, VassalTermsView.LevelCount(VassalTermsView.SetLevelCount(withBonus, 0)));
        var plain = Mining();
        Assert.Same(plain, VassalTermsView.SetLevelCount(plain, 2));
        Assert.Equal((0.0, 10.0, 30.0), (VassalTermsView.DefaultYears(1), VassalTermsView.DefaultYears(2), VassalTermsView.DefaultYears(3)));
    }

    [Fact]
    public void Fewer_levels_lose_data_only_when_a_level_that_goes_has_bonuses_or_ranges_of_its_own()
    {
        var on = Specialist();
        var thirdBonus = VassalTermsView.EditBonuses(on, 3, overlord: true, b => VassalTermsView.AddBonus(b, "pop_happiness"));
        var secondRange = VassalTermsView.EditStep(on, 2, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.6)] });
        var firstBonus = VassalTermsView.EditBonuses(on, 1, overlord: false, b => VassalTermsView.AddBonus(b, "pop_happiness"));

        Assert.False(VassalTermsView.LosesLevelData(on, 1));
        Assert.True(VassalTermsView.LosesLevelData(thirdBonus, 2));
        Assert.True(VassalTermsView.LosesLevelData(thirdBonus, 1));
        Assert.False(VassalTermsView.LosesLevelData(thirdBonus, 3));
        Assert.False(VassalTermsView.LosesLevelData(secondRange, 2));
        Assert.True(VassalTermsView.LosesLevelData(secondRange, 1));
        // Level I never goes (at least one level stays), more levels lose nothing, and neither does a type without levels.
        Assert.False(VassalTermsView.LosesLevelData(firstBonus, 1));
        Assert.False(VassalTermsView.LosesLevelData(firstBonus, 0));
        Assert.True(VassalTermsView.LosesLevelData(thirdBonus, 0));
        Assert.False(VassalTermsView.LosesLevelData(VassalTermsView.SetLevelCount(thirdBonus, 2), 3));
        Assert.False(VassalTermsView.LosesLevelData(VassalTermsView.EditStep(on, 3, s => s with { Years = 50 }), 2));
        Assert.False(VassalTermsView.LosesLevelData(Mining(), 1));
    }

    [Fact]
    public void Bonus_lists_are_edited_by_level_and_side_and_an_empty_list_is_null()
    {
        var t = Specialist();

        t = VassalTermsView.EditBonuses(t, 0, overlord: true, b => VassalTermsView.AddBonus(b, "country_minerals_produces_mult"));
        Assert.Equal([new Bonus("country_minerals_produces_mult", 0.1)], t.OverlordBonuses);
        t = VassalTermsView.EditBonuses(t, 0, overlord: true, b => VassalTermsView.SetBonus(b, 0, x => x with { Once = true }));
        Assert.True(t.OverlordBonuses![0].Once);
        t = VassalTermsView.EditBonuses(t, 0, overlord: false, b => VassalTermsView.AddBonus(b, "naval_cap_add"));
        Assert.Equal([new Bonus("naval_cap_add", 1)], t.SubjectBonuses);

        t = VassalTermsView.EditBonuses(t, 2, overlord: false, b => VassalTermsView.AddBonus(b, "pop_happiness"));
        Assert.Equal([new Bonus("pop_happiness", 1)], t.Levels!.Steps![1].Subject);
        Assert.Equal(t.Levels.Steps[1].Subject, VassalTermsView.Bonuses(t, 2, overlord: false));
        Assert.Empty(VassalTermsView.Bonuses(t, 3, overlord: true));
        Assert.Empty(VassalTermsView.Bonuses(t, 4, overlord: true));
        Assert.Same(t.OverlordBonuses, VassalTermsView.Bonuses(t, 0, overlord: true));

        Assert.Equal(t.SubjectBonuses, VassalTermsView.SetBonus(t.SubjectBonuses!, 5, x => x with { Value = 9 }));
        Assert.Equal(t.SubjectBonuses, VassalTermsView.RemoveBonus(t.SubjectBonuses!, -1));
        t = VassalTermsView.EditBonuses(t, 0, overlord: true, b => VassalTermsView.RemoveBonus(b, 0));
        Assert.Null(t.OverlordBonuses);
        t = VassalTermsView.EditBonuses(t, 2, overlord: false, b => VassalTermsView.RemoveBonus(b, 0));
        Assert.Null(t.Levels!.Steps![1].Subject);

        var plain = Mining();
        Assert.Same(plain, VassalTermsView.EditBonuses(plain, 1, overlord: false, b => VassalTermsView.AddBonus(b, "pop_happiness")));
    }

    [Fact]
    public void Bonus_values_are_typed_in_percent_for_mult_modifiers()
    {
        Assert.Equal("10", VassalTermsView.BonusInput(new Bonus("country_minerals_produces_mult", 0.1)));
        Assert.Equal("-2.5", VassalTermsView.BonusInput(new Bonus("diplo_weight_MULT", -0.025)));
        Assert.Equal("2.5", VassalTermsView.BonusInput(new Bonus("naval_cap_add", 2.5)));
        Assert.Equal("0", VassalTermsView.BonusInput(new Bonus("naval_cap_add", -0.00001)));
        Assert.Equal(0.1, VassalTermsView.BonusFromInput("country_minerals_produces_mult", 10), 12);
        Assert.Equal(3, VassalTermsView.BonusFromInput("naval_cap_add", 3));
        Assert.Equal(0.1, VassalTermsView.NewBonusValue("country_minerals_produces_mult"));
        Assert.Equal(1, VassalTermsView.NewBonusValue("naval_cap_add"));
        Assert.True(VassalTermsView.IsPercent("ship_speed_mult"));
        Assert.False(VassalTermsView.IsPercent("pop_happiness"));
    }

    [Fact]
    public void A_custom_types_level_cells_take_the_previous_level_until_they_have_their_own()
    {
        var type = VassalTermsView.EditStep(Specialist(), 2, s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.6)] });
        var settings = new VassalTermsSettings(Types: [type], Groups: [RareGroup()]);
        var rows = VassalTermsView.CustomRows(type, settings, Game);

        var basic = VassalTermsView.CustomLevelCells(type, rows[0]);
        Assert.Equal([1, 2, 3], basic.Select(c => c.Level));
        AssertRange(basic[0].Range, Basic, 0.3, 0.75, 0.3);
        AssertRange(basic[1].Range, Basic, 0.3, 0.6, 0.3);
        AssertRange(basic[2].Range, Basic, 0.3, 0.6, 0.3);
        Assert.Equal([true, true, false], basic.Select(c => c.Explicit));
        Assert.Equal(SubjectRanges.At(type.Contribution, type.Levels!.Steps, Basic, 3), basic[2].Range);
        Assert.All(basic, c => Assert.Null(c.Game));

        // Advanced isn't allowed (0 to 0) at every level; Rare has level I's range at every level.
        Assert.All(VassalTermsView.CustomLevelCells(type, rows[1]), c => Assert.True(VassalTermsView.IsNotAllowed(c.Range)));
        Assert.All(VassalTermsView.CustomLevelCells(type, rows[4]), c => AssertRange(c.Range, Rare, 0, 0.5, 0.25));
        // Without levels, only level I.
        Assert.Single(VassalTermsView.CustomLevelCells(Mining(), VassalTermsView.CustomRows(Mining(), settings, Game)[0]));
    }

    [Fact]
    public void Editing_a_level_cell_makes_it_explicit_and_resetting_it_takes_the_previous_level_again()
    {
        var settings = new VassalTermsSettings(Groups: [RareGroup()]);
        var type = Specialist();
        var basic = GroupOf(type, settings, Basic);

        var t = VassalTermsView.EditLevelRange(type, basic, 3, r => VassalTermsView.WithMin(r, 0.45));
        AssertRange(Assert.Single(t.Levels!.Steps![2].Contribution!), Basic, 0.45, 0.75, 0); // levels don't keep a starting value
        Assert.Null(t.Levels.Steps[1].Contribution);
        Assert.Equal(type.Contribution, t.Contribution);

        t = VassalTermsView.EditLevelRange(t, basic, 2, r => VassalTermsView.WithMax(r, 0.6));
        AssertRange(Assert.Single(t.Levels!.Steps![1].Contribution!), Basic, 0.3, 0.6, 0);
        AssertRange(Assert.Single(t.Levels.Steps[2].Contribution!), Basic, 0.45, 0.75, 0);

        var reset = VassalTermsView.ResetLevelRange(t, Basic, 3);
        Assert.Null(reset.Levels!.Steps![2].Contribution);
        AssertRange(VassalTermsView.CustomLevelCells(reset, VassalTermsView.CustomRows(reset, settings, Game)[0])[2].Range, Basic, 0.3, 0.6, 0.3);
        Assert.Same(t, VassalTermsView.ResetLevelRange(t, Basic, 1));

        // Level I is edited as before; a level the type hasn't changes nothing.
        Assert.Equal(VassalTermsView.EditRange(type, basic, r => VassalTermsView.WithMax(r, 0.5)), VassalTermsView.EditLevelRange(type, basic, 1, r => VassalTermsView.WithMax(r, 0.5)));
        var two = VassalTermsView.SetLevelCount(type, 2);
        Assert.Same(two, VassalTermsView.EditLevelRange(two, basic, 3, r => VassalTermsView.WithMax(r, 0.5)));
    }

    [Fact]
    public void Editing_a_later_level_of_a_custom_group_without_an_entry_gives_level_I_the_range_it_has()
    {
        var settings = new VassalTermsSettings(Groups: [RareGroup()]);
        var type = Specialist() with { Contribution = [new GroupRange(Basic, 0.3, 0.75, 0.3)] };
        var rare = GroupOf(type, settings, Rare);

        var t = VassalTermsView.EditLevelRange(type, rare, 2, r => VassalTermsView.WithMax(r, 0.1));

        AssertRange(VassalTermsView.Entry(t.Contribution, Rare)!, Rare, 0, 0.25, 0);
        AssertRange(Assert.Single(t.Levels!.Steps![1].Contribution!), Rare, 0, 0.1, 0);
        Assert.DoesNotContain(VassalValidator.Validate(t, settings with { Types = [t] }, Specialists, TechAddonCatalog.Empty), i => i.Level == TechIssueLevel.Error);
    }

    [Fact]
    public void Not_allowing_a_group_also_takes_away_its_level_ranges()
    {
        var settings = new VassalTermsSettings();
        var type = Specialist();
        var basic = GroupOf(type, settings, Basic);
        var t = VassalTermsView.EditLevelRange(type, basic, 2, r => VassalTermsView.WithMax(r, 0.6));

        var off = VassalTermsView.SetAllowed(t, basic, false);

        Assert.Null(VassalTermsView.Entry(off.Contribution, Basic));
        Assert.Null(off.Levels!.Steps![1].Contribution);
    }

    [Fact]
    public void A_level_I_range_of_0_to_0_is_not_allowed_at_any_level_whatever_the_later_levels_say()
    {
        var settings = new VassalTermsSettings();
        var t = VassalTermsView.EditStep(Specialist() with { Contribution = [new GroupRange(Basic, 0, 0)] }, 2,
            s => s with { Contribution = [new GroupRange(Basic, 0.3, 0.6)] });
        var row = VassalTermsView.CustomRows(t, settings, Game).Single(r => r.Group.Key == Basic);

        Assert.False(row.Allowed);
        var cells = VassalTermsView.CustomLevelCells(t, row);
        Assert.All(cells, c => AssertRange(c.Range, Basic, 0, 0, 0));
        Assert.Equal([true, false, false], cells.Select(c => c.Explicit)); // the level ranges are ignored
    }

    [Fact]
    public void Renaming_or_removing_a_group_updates_the_level_ranges_that_name_it()
    {
        var type = Mining() with { Levels = new SubjectLevels("bulwark", Steps: [new SubjectLevel(), new SubjectLevel(10, Contribution: [new GroupRange(Rare, 0, 0.1)])]) };
        var s = With(new VassalTermsSettings(Types: [type], Groups: [RareGroup()],
            BaseTypeEdits:
            [
                new TypeEdit("preset_bulwark", [], [new LevelRanges(2, [new GroupRange(Rare, 0, 0.2), new GroupRange(Basic, -0.5, 0.5)])]),
                new TypeEdit("preset_scholarium", [], [new LevelRanges(2, [new GroupRange(Rare, 0, 0.2)])]),
            ]));

        s = VassalTermsView.RenameGroup(s, 0, "Exotic", Specialists);
        const string exotic = "resource_subsidies_faz_exotic";
        Assert.Equal(exotic, s.VassalTerms!.Types![0].Levels!.Steps![1].Contribution![0].Group);
        Assert.Equal([exotic, Basic], s.VassalTerms.BaseTypeEdits![0].Levels![0].Contribution.Select(r => r.Group));
        Assert.Equal(exotic, s.VassalTerms.BaseTypeEdits![1].Levels![0].Contribution[0].Group);

        s = VassalTermsView.RemoveGroup(s, 0, Specialists);
        Assert.Null(s.VassalTerms!.Types![0].Levels!.Steps![1].Contribution);
        var edit = Assert.Single(s.VassalTerms.BaseTypeEdits!); // Scholarium's change had nothing else
        Assert.Equal("preset_bulwark", edit.Type);
        Assert.Equal([Basic], Assert.Single(edit.Levels!).Contribution.Select(r => r.Group));
    }

    [Fact]
    public void Built_in_specialists_have_a_column_per_level_with_the_games_ranges()
    {
        Assert.Equal(3, VassalTermsView.SpecialistLevels(Specialists.FindPreset("preset_bulwark")!, Specialists));
        Assert.Equal(2, VassalTermsView.SpecialistLevels(Specialists.FindPreset("preset_scholarium")!, Specialists));
        Assert.Equal(0, VassalTermsView.SpecialistLevels(Specialists.FindPreset("preset_vassal")!, Specialists));
        Assert.Equal(0, VassalTermsView.SpecialistLevels(Specialists.FindPreset("preset_guard")!, Specialists)); // its specialist type isn't in the files

        var cells = BulwarkCells(new VassalTermsSettings(), OrTiers);
        Assert.Equal([1, 2, 3], cells.Select(c => c.Level));
        AssertRange(cells[0].Range, OrTiers, -0.75, 0.75, 0);
        AssertRange(cells[1].Range, OrTiers, 0.3, 0.75, 0);
        AssertRange(cells[2].Range, OrTiers, 0.1, 0.75, 0);
        Assert.All(cells, c => Assert.Equal(c.Range, c.Game));
        Assert.All(cells, c => Assert.False(c.Explicit || c.Changed));
        // The starting value is level I's at every level.
        Assert.All(BulwarkCells(new VassalTermsSettings(), Tiers), c => Assert.Equal(-0.3, c.Range.Default, 6));
    }

    [Fact]
    public void A_change_without_levels_applies_its_range_at_every_level_and_one_with_levels_keeps_the_games_where_it_has_none()
    {
        var old = new VassalTermsSettings(BaseTypeEdits: [new TypeEdit("preset_bulwark", [new GroupRange(OrTiers, -0.5, 0.5)])]);
        Assert.All(BulwarkCells(old, OrTiers), c => AssertRange(c.Range, OrTiers, -0.5, 0.5, 0));
        Assert.Equal([true, true, true], BulwarkCells(old, OrTiers).Select(c => c.Changed));

        var edit = new TypeEdit("preset_bulwark", [new GroupRange(OrTiers, -0.5, 0.5)], [new LevelRanges(3, [new GroupRange(OrTiers, 0.2, 0.4)])]);
        var cells = BulwarkCells(new VassalTermsSettings(BaseTypeEdits: [edit]), OrTiers);
        AssertRange(cells[1].Range, OrTiers, 0.3, 0.75, 0);
        AssertRange(cells[2].Range, OrTiers, 0.2, 0.4, 0);
        Assert.Equal([true, false, true], cells.Select(c => c.Explicit));
        var game = Specialists.FindGroup(OrTiers)!;
        foreach (var c in cells)
        {
            var at = SubjectRanges.AtEdit(edit.Contribution, edit.Levels, game, "preset_bulwark", c.Level);
            Assert.Equal((at.Min, at.Max), (c.Range.Min, c.Range.Max));
        }
    }

    [Fact]
    public void Editing_a_built_in_specialists_level_stores_every_level_of_that_group_and_the_games_ranges_again_drop_the_change()
    {
        var s = With(new VassalTermsSettings());

        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", OrTiers, 2, r => VassalTermsView.WithMax(r, 0.6));

        // The group edited gets level I (with the starting value) and every later level, the game's where unedited; the other groups nothing.
        var edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        Assert.Equal([OrTiers], edit.Contribution.Select(r => r.Group));
        Assert.Equal([2, 3], edit.Levels!.Select(l => l.Level));
        Assert.All(edit.Levels!, l => Assert.Equal([OrTiers], l.Contribution.Select(r => r.Group)));
        AssertRange(VassalTermsView.Entry(edit.Contribution, OrTiers)!, OrTiers, -0.75, 0.75, 0);
        AssertRange(VassalTermsView.Entry(edit.Levels![0].Contribution, OrTiers)!, OrTiers, 0.3, 0.6, 0);
        AssertRange(VassalTermsView.Entry(edit.Levels[1].Contribution, OrTiers)!, OrTiers, 0.1, 0.75, 0);
        var issues = VassalValidator.Validate(edit, s.VassalTerms, Specialists, TechAddonCatalog.Empty);
        Assert.DoesNotContain(issues, i => i.Level == TechIssueLevel.Error);
        // The level left as the game has it doesn't warn about the starting value (the game's own range there excludes it); the level changed
        // here does.
        var start = Assert.Single(issues, i => i.Message.StartsWith("At level"));
        Assert.Equal((OrTiers, "At level 2 the starting value 0% is outside the allowed range."), (start.Group, start.Message));
        Assert.True(BulwarkCells(s.VassalTerms, OrTiers)[1].Changed);

        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", OrTiers, 2, r => VassalTermsView.WithMax(r, 0.75));
        Assert.Null(s.VassalTerms!.BaseTypeEdits);
    }

    [Fact]
    public void Editing_level_I_of_a_built_in_specialist_also_stores_its_levels_and_keeps_what_an_old_change_did_at_every_level()
    {
        var s = With(new VassalTermsSettings(BaseTypeEdits: [new TypeEdit("preset_bulwark", [new GroupRange(OrTiers, -0.5, 0.5)])]));

        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", Strategic, 1, r => VassalTermsView.WithDefault(r, 0.2));

        var edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        AssertRange(VassalTermsView.Entry(edit.Contribution, Strategic)!, Strategic, -0.75, 0.75, 0.2);
        AssertRange(VassalTermsView.Entry(edit.Levels![0].Contribution, OrTiers)!, OrTiers, -0.5, 0.5, 0);
        AssertRange(VassalTermsView.Entry(edit.Levels[1].Contribution, OrTiers)!, OrTiers, -0.5, 0.5, 0);
    }

    [Fact]
    public void Resetting_a_built_in_specialists_row_takes_the_group_out_at_every_level_and_the_last_one_drops_the_change()
    {
        var s = With(new VassalTermsSettings());
        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", OrTiers, 2, r => VassalTermsView.WithMax(r, 0.6));
        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", Strategic, 3, r => VassalTermsView.WithMin(r, 0));

        // Back to the game's: the group has no entries, so it follows the game (and other mods) again.
        s = VassalTermsView.ResetTypeLevels(s, Specialists, "preset_bulwark", OrTiers);
        var edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        Assert.Equal([Strategic], edit.Contribution.Select(r => r.Group));
        Assert.All(edit.Levels!, l => Assert.Equal([Strategic], l.Contribution.Select(r => r.Group)));
        AssertRange(VassalTermsView.Entry(edit.Levels![1].Contribution, Strategic)!, Strategic, 0, 0.75, 0);
        Assert.All(BulwarkCells(s.VassalTerms!, OrTiers), c => Assert.False(c.Explicit || c.Changed));

        s = VassalTermsView.ResetTypeLevels(s, Specialists, "preset_bulwark", Strategic);
        Assert.Null(s.VassalTerms!.BaseTypeEdits);
    }

    [Fact]
    public void An_unknown_group_on_a_built_in_specialist_can_only_be_taken_out_at_every_level()
    {
        const string gone = "resource_subsidies_faz_gone";
        var s = With(new VassalTermsSettings(BaseTypeEdits:
            [new TypeEdit("preset_bulwark", [new GroupRange(gone, -0.3, 0.3)], [new LevelRanges(2, [new GroupRange(gone, 0, 0.3)])])]));
        Assert.False(BulwarkRow(s.VassalTerms!, gone).Group.Known);

        // Its range can't be edited, only taken out, from every level; nothing else left drops the change.
        Assert.Same(s, VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", gone, 1, r => VassalTermsView.WithMax(r, 0.5)));
        Assert.Null(VassalTermsView.ResetTypeLevels(s, Specialists, "preset_bulwark", gone).VassalTerms!.BaseTypeEdits);

        // With other ranges the change stays as it is without the group (an old change without levels keeps having none).
        var other = With(new VassalTermsSettings(BaseTypeEdits:
        [
            new TypeEdit("preset_bulwark", [new GroupRange(gone, -0.3, 0.3), new GroupRange(Basic, -0.5, 0.5)],
                [new LevelRanges(2, [new GroupRange(gone, 0, 0.3)]), new LevelRanges(3, [new GroupRange(gone, 0, 0.3), new GroupRange(Basic, 0, 0.5)])]),
        ]));
        var edit = Assert.Single(VassalTermsView.ResetTypeLevels(other, Specialists, "preset_bulwark", gone).VassalTerms!.BaseTypeEdits!);
        Assert.Equal([Basic], edit.Contribution.Select(r => r.Group));
        var level = Assert.Single(edit.Levels!);
        Assert.Equal((3, Basic), (level.Level, Assert.Single(level.Contribution).Group));
        var old = With(new VassalTermsSettings(BaseTypeEdits: [new TypeEdit("preset_bulwark", [new GroupRange(gone, -0.3, 0.3), new GroupRange(Basic, -0.5, 0.5)])]));
        edit = Assert.Single(VassalTermsView.ResetTypeLevels(old, Specialists, "preset_bulwark", gone).VassalTerms!.BaseTypeEdits!);
        Assert.Equal([Basic], edit.Contribution.Select(r => r.Group));
        Assert.Null(edit.Levels);
    }

    [Fact]
    public void A_built_in_specialists_change_stores_a_custom_group_only_once_it_is_edited_and_a_reset_lets_it_follow_its_own_range_again()
    {
        var s = With(new VassalTermsSettings(Groups: [RareGroup()]));

        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", Basic, 2, r => VassalTermsView.WithMax(r, 0.5));
        var edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        Assert.Equal([Basic], edit.Contribution.Select(r => r.Group));
        Assert.Null(VassalTermsView.Entry(edit.Contribution, Rare));
        Assert.All(edit.Levels!, l => Assert.Null(VassalTermsView.Entry(l.Contribution, Rare)));

        // Edited, it is stored at every level like the game's groups, and later edits keep it.
        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", Rare, 2, r => VassalTermsView.WithMax(r, 0.1));
        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", Basic, 3, r => VassalTermsView.WithMax(r, 0.5));
        edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        AssertRange(VassalTermsView.Entry(edit.Contribution, Rare)!, Rare, 0, 0.25, 0);
        AssertRange(VassalTermsView.Entry(edit.Levels![0].Contribution, Rare)!, Rare, 0, 0.1, 0);
        AssertRange(VassalTermsView.Entry(edit.Levels[1].Contribution, Rare)!, Rare, 0, 0.25, 0);

        // Reset, it has no entries again; the change stays for Basic.
        s = VassalTermsView.ResetTypeLevels(s, Specialists, "preset_bulwark", Rare);
        edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        Assert.Null(VassalTermsView.Entry(edit.Contribution, Rare));
        Assert.All(edit.Levels!, l => Assert.Null(VassalTermsView.Entry(l.Contribution, Rare)));
        AssertRange(VassalTermsView.Entry(edit.Levels![0].Contribution, Basic)!, Basic, -0.75, 0.5, 0);
    }

    [Fact]
    public void Editing_a_built_in_specialists_group_adds_no_entries_for_the_game_groups_it_leaves_alone()
    {
        var s = With(new VassalTermsSettings());

        s = VassalTermsView.EditTypeLevelRange(s, Specialists, "preset_bulwark", Basic, 2, r => VassalTermsView.WithMax(r, 0.5));

        var edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        Assert.Null(VassalTermsView.Entry(edit.Contribution, Advanced));
        Assert.All(edit.Levels!, l => Assert.Null(VassalTermsView.Entry(l.Contribution, Advanced)));
        Assert.All(BulwarkCells(s.VassalTerms!, Advanced), c => Assert.False(c.Explicit || c.Changed));
        // A group the change has an entry for is kept, made explicit at every level; an old change's range applies at every level, so it stays so.
        var old = With(new VassalTermsSettings(BaseTypeEdits: [new TypeEdit("preset_bulwark", [new GroupRange(Advanced, -0.5, 0.5)])]));
        edit = Assert.Single(VassalTermsView.EditTypeLevelRange(old, Specialists, "preset_bulwark", Basic, 2, r => VassalTermsView.WithMax(r, 0.5)).VassalTerms!.BaseTypeEdits!);
        Assert.Equal([Basic, Advanced], edit.Contribution.Select(r => r.Group));
        Assert.All(edit.Levels!, l => AssertRange(VassalTermsView.Entry(l.Contribution, Advanced)!, Advanced, -0.5, 0.5, 0));
    }

    [Fact]
    public void A_level_entry_without_ranges_counts_as_none_for_the_build_the_validator_and_the_grid()
    {
        var edit = new TypeEdit("preset_bulwark", [new GroupRange(Tiers, -0.6, -0.15, -0.3)], [new LevelRanges(2, [])]);
        var s = new VassalTermsSettings(BaseTypeEdits: [edit]);

        // The build writes only the level I line, which comes after the game's level lines, so it applies at every level ...
        var text = AddonBuilder.VassalText(Specialists.FindGroup(Tiers)!, s, Specialists, TechAddonCatalog.Empty);
        Assert.Contains("modifier = { set = -0.6 agreement_preset = preset_bulwark } # Faz Addons", text);
        Assert.DoesNotContain("has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons", text);
        // ... as the grid shows it, and the validator warns as for a change without levels.
        Assert.All(BulwarkCells(s, Tiers), c => AssertRange(c.Range, Tiers, -0.6, -0.15, -0.3));
        Assert.Contains(VassalValidator.Validate(edit, s, Specialists, TechAddonCatalog.Empty), i => i.Message.Contains("every specialist tier"));
        Assert.False(SubjectRanges.HasLevelRanges(edit.Levels));
    }

    [Fact]
    public void A_change_with_levels_to_a_type_without_a_specialist_can_be_reset()
    {
        // The specialist is gone (or never was): the change's level ranges can't apply, and a reset takes them away too.
        var s = With(new VassalTermsSettings(BaseTypeEdits:
            [new TypeEdit("preset_vassal", [new GroupRange(Basic, -0.5, 0.5)], [new LevelRanges(2, [new GroupRange(Advanced, 0, 0.5)])])]));
        Assert.Null(VassalTermsView.ResetTypeLevels(s, Specialists, "preset_vassal", Basic).VassalTerms!.BaseTypeEdits);

        // A group with only level ranges offers the reset too.
        var levelsOnly = With(new VassalTermsSettings(BaseTypeEdits: [new TypeEdit("preset_vassal", [], [new LevelRanges(2, [new GroupRange(Advanced, 0, 0.5)])])]));
        Assert.True(VassalTermsView.HasTypeEntry(levelsOnly.VassalTerms!, "preset_vassal", Advanced));
        Assert.False(VassalTermsView.HasTypeEntry(levelsOnly.VassalTerms!, "preset_vassal", Basic));
        Assert.Null(VassalTermsView.ResetTypeLevels(levelsOnly, Specialists, "preset_vassal", Advanced).VassalTerms!.BaseTypeEdits);
    }

    [Fact]
    public void Types_without_specialist_levels_edit_level_I_as_before()
    {
        var s = With(new VassalTermsSettings());

        Assert.Equal(VassalTermsView.EditTypeRange(s, Game, "preset_tributary", Basic, r => VassalTermsView.WithMax(r, 0.6)),
            VassalTermsView.EditTypeLevelRange(s, Game, "preset_tributary", Basic, 1, r => VassalTermsView.WithMax(r, 0.6)));
        Assert.Same(s, VassalTermsView.EditTypeLevelRange(s, Game, "preset_tributary", Basic, 2, r => VassalTermsView.WithMax(r, 0.6)));
        var edited = VassalTermsView.EditTypeRange(s, Game, "preset_tributary", Basic, r => VassalTermsView.WithMax(r, 0.6));
        Assert.Null(VassalTermsView.ResetTypeLevels(edited, Game, "preset_tributary", Basic).VassalTerms!.BaseTypeEdits);
    }

    [Fact]
    public void A_built_in_change_keeps_its_levels_when_its_last_level_I_range_goes()
    {
        var s = With(new VassalTermsSettings(BaseTypeEdits:
            [new TypeEdit("preset_bulwark", [new GroupRange(Basic, -0.5, 0.5)], [new LevelRanges(2, [new GroupRange(Basic, -0.4, 0.4)])])]));

        s = VassalTermsView.ResetTypeRange(s, "preset_bulwark", Basic);

        var edit = Assert.Single(s.VassalTerms!.BaseTypeEdits!);
        Assert.Empty(edit.Contribution);
        Assert.Single(edit.Levels!);
    }

    [Fact]
    public void Texts_of_bonuses_and_levels()
    {
        var settings = new VassalTermsSettings();
        Assert.Equal("custom · specialist · 3 levels", VassalTermsView.CustomNote(Specialist(), settings, Game));
        Assert.Equal("custom · specialist · 1 level", VassalTermsView.CustomNote(VassalTermsView.SetLevelCount(Specialist(), 1), settings, Game));
        Assert.Equal("custom · 2 bonuses", VassalTermsView.CustomNote(Mining() with { SubjectBonuses = [new Bonus("a", 1)], OverlordBonuses = [new Bonus("b", 1)] }, settings, Game));
        Assert.Equal("custom · 1 bonus", VassalTermsView.CustomNote(Mining() with { OverlordBonuses = [new Bonus("b", 1, Once: true)] }, settings, Game));
        Assert.Equal("custom · from Tributary", VassalTermsView.CustomNote(Mining(), settings, Game));
        Assert.Equal(2, VassalTermsView.BonusCount(Mining() with { SubjectBonuses = [new Bonus("a", 1), new Bonus("c", 1)] }));

        Assert.Equal(["Level I", "Level II", "Level III"], new[] { 1, 2, 3 }.Select(VassalTermsView.LevelName));
        Assert.Equal("years at 100 loyalty", VassalTermsView.YearsSuffix(2));
        Assert.Equal("more years", VassalTermsView.YearsSuffix(3));
    }

    [Fact]
    public void The_keys_a_custom_type_makes_come_from_its_key()
    {
        Assert.Equal("specialist_faz_mining_concession", VassalValidator.SpecialistKey("preset_faz_mining_concession"));
        Assert.Equal("faz_conditions_mining_concession", VassalValidator.ConditionsKey("preset_faz_mining_concession"));
        Assert.Equal("faz_mining_concession_2_overlord", VassalValidator.PerkKey("preset_faz_mining_concession", 2, overlord: true));
        Assert.Equal("faz_mining_concession_1_subject", VassalValidator.PerkKey("preset_faz_mining_concession", 1, overlord: false));
    }

    [Fact]
    public void The_generated_preview_lists_each_part_under_its_file()
    {
        var lf = ((char)10).ToString();
        var text = new VassalTypeText("preset_x = { }" + lf, "faz_conditions_x = { }" + lf, "specialist_faz_x = { }" + lf, "", "faz_x_1_subject = { }" + lf);

        Assert.Equal(string.Join(lf,
            "# " + AddonBuilder.VassalPresetsPath, "preset_x = { }", "",
            "# " + AddonBuilder.VassalGroupsPath, "faz_conditions_x = { }", "specialist_faz_x = { }", "",
            "# " + AddonBuilder.VassalPerksPath, "faz_x_1_subject = { }", ""), VassalTermsView.GeneratedText(text));
        Assert.Equal("# " + AddonBuilder.VassalPresetsPath + lf + "preset_x = { }" + lf, VassalTermsView.GeneratedText(new VassalTypeText("preset_x = { }" + lf, "", "", "", "")));
    }

    [Fact]
    public void Percentages_ranges_and_bar_positions()
    {
        Assert.Equal("+30%", VassalTermsView.Percent(0.3));
        Assert.Equal("−45%", VassalTermsView.Percent(-0.45));
        Assert.Equal("0%", VassalTermsView.Percent(-0.0001));
        Assert.Equal("+15% … +60%", VassalTermsView.RangeText(new GroupRange(Basic, 0.15, 0.6)));
        Assert.Equal("not allowed", VassalTermsView.RangeText(new GroupRange(Basic, 0, 0)));
        Assert.Equal(0, VassalTermsView.BarPosition(-0.75));
        Assert.Equal(0.5, VassalTermsView.BarPosition(0), 6);
        Assert.Equal(1, VassalTermsView.BarPosition(2));
        Assert.Equal("2", VassalTermsView.Number(2.0));
        Assert.Equal("0", VassalTermsView.Number(-0.00001));
        Assert.Equal(TechIssueLevel.Error, VassalTermsView.Badge([new VassalIssue(TechIssueLevel.Warning, "a", "w"), new VassalIssue(TechIssueLevel.Error, "b", "e")]));
        Assert.Equal(TechIssueLevel.Warning, VassalTermsView.Badge([new VassalIssue(TechIssueLevel.Warning, "a", "w")]));
        Assert.Null(VassalTermsView.Badge([]));
    }
}
