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
