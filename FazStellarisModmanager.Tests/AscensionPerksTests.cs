using FazStellarisModmanager.Core.Conditions;
using FazStellarisModmanager.Core.Saves;
using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public sealed class AscensionPerksTests : IDisposable
{
    readonly TempDir _tmp = new();
    readonly List<ContentSource> _sources = [];

    public void Dispose()
    {
        foreach (var s in _sources) s.Dispose();
        _tmp.Dispose();
    }

    const string Technologies = """
        tech_a = { area = physics tier = 0 cost = 1 }
        tech_b = { area = physics tier = 3 cost = 1 }
        tech_c = { area = society tier = 2 cost = 1 }
        tech_d = { area = engineering tier = 1 cost = 1 }
        """;

    const string Names = "l_english:\n tech_a:0 \"Alpha\"\n tech_b:0 \"Beta\"\n tech_c:0 \"Gamma\"\n tech_d:0 \"Delta\"\n"
        + " ap_giver:0 \"§YGiver§!\"\n ap_giver_desc:0 \"It gives.\"\n ap_rival:0 \"Rival\"\n ap_plain:0 \"Plain\"\n ap_mod:0 \"A Mod Perk\"\n"
        + " needs_beta:0 \"£trigger_no£ Requires §YBeta§!\"\n perk_text:0 \"Does a thing\"\n mod_build_speed_mult:0 \"Build Speed\"\n";

    TechDatabase Build(string perks, string? modPerks = null, string scriptedTriggers = "", string scriptedEffects = "")
    {
        _tmp.Write("base/common/technology/00.txt", Technologies);
        _tmp.Write("base/common/ascension_perks/00.txt", perks);
        _tmp.Write("base/common/scripted_triggers/00.txt", scriptedTriggers);
        _tmp.Write("base/common/scripted_effects/00.txt", scriptedEffects);
        _tmp.Write("base/common/scripted_variables/00.txt", "@everywhere = 0.5\n");
        _tmp.Write("base/localisation/english/x_l_english.yml", Names);
        _sources.Add(ContentSource.FromPath("Base game", Path.Combine(_tmp.Path, "base"), isBaseGame: true));
        if (modPerks is not null)
        {
            _tmp.Write("mod/common/ascension_perks/zz.txt", modPerks);
            _sources.Add(ContentSource.FromPath("Mod", Path.Combine(_tmp.Path, "mod")));
        }
        return TechDatabase.Build(_sources);
    }

    AscensionPerk Perk(string body, string scriptedTriggers = "", string scriptedEffects = "") =>
        Assert.Single(Build($"@local = 3\nap_giver = {{ {body} on_enabled = {{ give_technology = tech_a }} }}\nap_rival = {{ }}\nap_plain = {{ }}",
            scriptedTriggers: scriptedTriggers, scriptedEffects: scriptedEffects).Perks);

    static HashSet<string> Set(params string[] items) => new(items, StringComparer.OrdinalIgnoreCase);

    static EmpireFacts Facts(string[]? techs = null, string[]? perks = null, bool nomadic = false) =>
        new(Set(techs ?? []), Set(), Set(), Set(perks ?? []), Set(), Set(), Set(), null, null, "default", Set(), true,
            Standing: new CountryStanding(null, nomadic, new Dictionary<string, double>(), [], [], false, false, false, false, false, null, []));

    // "✓ text" lines, children indented.
    static List<string> Lines(IReadOnlyList<PerkRequirement> list, int depth = 0) => list.SelectMany(r =>
        new[] { new string(' ', depth * 2) + (r.Mark switch { Truth.True => "✓ ", Truth.False => "✗ ", Truth.Unknown => "? ", _ => "" }) + r.Text }
            .Concat(Lines(r.Children, depth + 1))).ToList();

    [Fact]
    public void Perks_that_give_technologies_are_listed_by_name()
    {
        var db = Build("""
            ap_giver = { on_enabled = {
                if = { limit = { NOT = { has_technology = tech_b } } add_research_option = tech_b }
                give_technology = { tech = tech_d }
            } }
            ap_plain = { modifier = { build_speed_mult = 0.1 } }
            """, "ap_mod = { on_enabled = { add_tech_progress = { tech = tech_a progress = 0.25 } } }");

        Assert.Equal(["ap_mod", "ap_giver"], db.Perks.Select(p => p.Key));
        var giver = db.Perk("AP_GIVER")!;
        Assert.Equal(("Giver", "It gives.", "Base game"), (giver.Name, giver.Description, giver.Source.SourceName));
        Assert.Equal(["tech_d", "tech_b"], giver.Gives.Select(g => g.TechKey));      // by tier, then name
        Assert.Equal(["Gives", "Research option"], giver.Gives.Select(g => GrantText.Badge(g.Grant.Grants)));
        Assert.Null(db.Perk("ap_mod")!.Description);
        Assert.Equal(["ap_mod"], db.PerksGiving("tech_a").Select(p => p.Key));
        Assert.Empty(db.PerksGiving("tech_c"));
        Assert.Null(db.Perk("ap_plain"));
        Assert.Equal("Plain", db.PerkName("ap_plain"));
        Assert.Equal("ap_other", db.PerkName("ap_other"));
    }

    [Fact]
    public void Perks_that_can_never_be_picked_are_hidden_everywhere()
    {
        var db = Build("""
            ap_giver = { potential = { always = no } on_enabled = { give_technology = tech_a } }
            ap_plain = { potential = { is_nomadic = no } on_enabled = { give_technology = tech_a } }
            """);
        Assert.Equal(["ap_plain"], db.Perks.Select(p => p.Key));
        Assert.Equal(["ap_plain"], db.GrantSources("tech_a").Select(g => g.Id));
    }

    [Fact]
    public void The_last_definition_is_the_perk()
    {
        var db = Build("ap_giver = { on_enabled = { give_technology = tech_a } }\nap_plain = { on_enabled = { give_technology = tech_a } }",
            "ap_giver = { on_enabled = { give_technology = tech_c } }\nap_plain = { }");
        var perk = Assert.Single(db.Perks);
        Assert.Equal(("ap_giver", "Mod"), (perk.Key, perk.Source.SourceName));
        Assert.Equal(["tech_c"], perk.Gives.Select(g => g.TechKey));
    }

    [Fact]
    public void Effects_come_from_the_modifier_and_the_texts()
    {
        var perk = Perk("""
            modifier = { build_speed_mult = @everywhere fleet_cap_add = @local custom_tooltip = perk_text }
            custom_tooltip_with_modifiers = perk_text
            custom_tooltip = no_such_text
            """);
        Assert.Equal([("Build Speed", "+50%"), ("fleet_cap_add", "+3")], perk.Bonuses.Select(b => (b.Name, b.Display)));
        Assert.Equal(["Does a thing"], perk.Texts);
    }

    [Fact]
    public void A_text_that_only_lists_the_technologies_given_is_left_out()
    {
        var db = Build("""
            ap_giver = { on_enabled = { custom_tooltip = list_text custom_tooltip = more_text give_technology = tech_a add_research_option = tech_b } }
            """);
        _tmp.Write("base/localisation/english/y_l_english.yml",
            "l_english:\n list_text:0 \"Research options gained:\\n £physics£ §YAlpha§!\\n - $tech_b$\"\n more_text:0 \"Options:\\n Alpha\\n Opens the way to Gamma\"\n");
        db = TechDatabase.Build(_sources);
        Assert.Equal(["Options:\n Alpha\n Opens the way to Gamma"], db.Perks[0].Texts);
    }

    [Fact]
    public void Names_of_what_it_needs_are_found_in_a_text()
    {
        var db = Build("""
            ap_giver = { possible = { has_technology = tech_a has_technology = tech_b has_ascension_perk = ap_plain has_ascension_perk = ap_rival } on_enabled = { give_technology = tech_c } }
            ap_plain = { }
            ap_rival = { }
            """);
        _tmp.Write("base/localisation/english/y_l_english.yml", "l_english:\n tech_b:0 \"Alpha Two\"\n");
        db = TechDatabase.Build(_sources);
        var pieces = AscensionPerks.Pieces(db.Perks[0], db, "Requires alpha Two, Alpha or the Plain perk. Alphabet, Gamma.");
        Assert.Equal([("Requires ", null, false), ("alpha Two", "tech_b", false), (", ", null, false), ("Alpha", "tech_a", false), (" or the ", null, false),
            ("Plain", "ap_plain", true), (" perk. Alphabet, Gamma.", null, false)], pieces.Select(p => (p.Text, p.Key, p.IsPerk)));
        Assert.Equal([("Nothing", null, false)], AscensionPerks.Pieces(db.Perks[0], db, "Nothing").Select(p => (p.Text, p.Key, p.IsPerk)));
    }

    [Fact]
    public void Changed_variables_are_found_and_starting_one_is_not_a_change()
    {
        var db = Build("""
            @step = 2
            ap_giver = { on_enabled = {
                give_technology = tech_a
                custom_tooltip = perk_text
                hidden_effect = {
                    IF = { limit = { NOT = { is_variable_set = can_spawn } } set_variable = { which = can_spawn value = 1 } }
                    ELSE = { change_variable = { which = can_spawn value = 1 } }
                    if = { limit = { NOT = { is_variable_set = cost } } set_variable = { which = cost value = 0 } }
                    change_variable = { which = cost value = -2.5 }
                    set_variable = { which = mode value = @step }
                    change_variable = { which = mixed value = 1 }
                    set_variable = { which = mixed value = 7 }
                    change_variable = { which = copy value = other_var }
                    capital_scope = { set_variable = { which = on_a_planet value = 1 } }
                    raise_it = yes
                }
            } }
            """, scriptedEffects: "raise_it = { change_variable = { which = via_effect value = 1 } }");
        var perk = Assert.Single(db.Perks);
        Assert.Equal(["can_spawn +1", "cost -2.5", "mode = 2", "mixed +1", "mixed = 7", "copy + other_var", "via_effect +1"],
            perk.Variables.Select(v => v.ToString()));
        Assert.Equal(["Does a thing"], perk.Texts);
    }

    [Fact]
    public void What_it_needs_is_read_from_possible()
    {
        var perk = Perk("""
            potential = { has_technology = tech_d }
            possible = {
                custom_tooltip = { fail_text = needs_beta has_technology = tech_b }
                OR = { has_technology = tech_c has_technology = tech_c }
                NOT = { has_technology = tech_a }
                has_technology = no_such_tech
                needs_plain = yes
                never_rival = no
                if = { limit = { has_technology = tech_d } has_ascension_perk = no_such_perk }
            }
            """, scriptedTriggers: "needs_plain = { hidden_trigger = { has_ascension_perk = ap_plain } }\nnever_rival = { has_ascension_perk = ap_rival }");
        Assert.Equal(["tech_b", "tech_c"], perk.NeedsTechs);
        Assert.Equal(["ap_plain"], perk.NeedsPerks);
    }

    [Fact]
    public void A_needed_perk_with_several_versions_is_listed_once()
    {
        var db = Build("""
            ap_mod = { possible = { OR = { has_ascension_perk = ap_rival has_ascension_perk = ap_rival_2 has_ascension_perk = ap_plain has_ascension_perk = ap_plain_2 } } on_enabled = { give_technology = tech_a } }
            ap_rival = { }
            ap_rival_2 = { on_enabled = { give_technology = tech_a } }
            ap_plain = { }
            ap_plain_2 = { }
            """);
        _tmp.Write("base/localisation/english/y_l_english.yml", "l_english:\n ap_rival_2:0 \"Rival\"\n ap_plain_2:0 \"Plain\"\n");
        db = TechDatabase.Build(_sources);
        Assert.Equal(["ap_rival_2", "ap_plain"], db.Perk("ap_mod")!.NeedsPerks);      // the version that is shown itself, else the first
    }

    [Fact]
    public void Requirements_are_marked_for_the_empire()
    {
        var db = Build("""
            @few = 1
            ap_giver = {
                possible = {
                    custom_tooltip = { fail_text = needs_beta has_technology = tech_b }
                    OR = { has_technology = tech_c has_ascension_perk = ap_plain }
                    hidden_trigger = { has_technology = tech_d }
                    NOT = { has_ascension_perk = ap_rival }
                    custom_tooltip = { fail_text = no_such_text num_ascension_perks > @few }
                    exists = federation
                }
                on_enabled = { give_technology = tech_a }
            }
            """);
        Assert.Equal(
        [
            "✗ Requires Beta",
            "✓ One of",
            "  ✓ Technology: Gamma",
            "  ✗ Ascension perk: Plain",
            "✗ Technology: Delta",
            "✓ not Ascension perk: Rival",
            "✗ num_ascension_perks > 1",
            "✗ exists = federation",
        ], Lines(AscensionPerks.Requirements(db.Perks[0], db, Facts(techs: ["tech_c"]))));

        // Without a live game the requirements are listed without marks.
        Assert.All(AscensionPerks.Requirements(db.Perks[0], db, null), r => Assert.Null(r.Mark));
        // An older host sends no standing.
        Assert.Equal("? exists = federation", Lines(AscensionPerks.Requirements(db.Perks[0], db, Facts() with { Standing = null }))[^1]);
    }

    [Fact]
    public void Only_the_branches_that_may_apply_are_listed()
    {
        var db = Build("""
            ap_giver = {
                possible = {
                    if = { limit = { has_technology = tech_c } has_technology = tech_b }
                    else_if = { limit = { some_trigger = yes } has_technology = tech_d }
                    else = { has_ascension_perk = ap_plain }
                }
                on_enabled = { give_technology = tech_a }
            }
            """);
        var perk = db.Perks[0];
        Assert.Equal(["✗ Technology: Beta"], Lines(AscensionPerks.Requirements(perk, db, Facts(techs: ["tech_c"]))));
        // Whether a branch applies isn't known here: what it asks for is only settled when it is met anyway.
        Assert.Equal(["? If Some trigger", "  ✗ Technology: Delta", "✓ Otherwise", "  ✓ Ascension perk: Plain"],
            Lines(AscensionPerks.Requirements(perk, db, Facts(perks: ["ap_plain"]))));
        Assert.Equal(["✓ If Some trigger", "  ✓ Technology: Delta", "? Otherwise", "  ✗ Ascension perk: Plain"],
            Lines(AscensionPerks.Requirements(perk, db, Facts(techs: ["tech_d"]))));
        Assert.Equal(["If Technology: Gamma", "  Technology: Beta", "If Some trigger", "  Technology: Delta", "Otherwise", "  Ascension perk: Plain"],
            Lines(AscensionPerks.Requirements(perk, db, null)));
    }

    [Fact]
    public void No_requirements_is_an_empty_list() =>
        Assert.Empty(AscensionPerks.Requirements(Perk(""), Build("ap_x = { }"), Facts()));

    [Fact]
    public void Offered_leaves_out_that_it_was_not_taken_yet()
    {
        var db = Build("""
            ap_giver = {
                potential = { NOR = { has_ascension_perk = ap_giver has_ascension_perk = ap_rival } NOT = { has_ascension_perk = ap_giver } is_nomadic = no }
                on_enabled = { give_technology = tech_a }
            }
            ap_plain = { on_enabled = { give_technology = tech_a } }
            ap_mod = { potential = { NOT = { mod_taken = yes } mod_taken_again = no rival_taken = no } on_enabled = { give_technology = tech_a } }
            """, scriptedTriggers: "mod_taken = { has_ascension_perk = ap_mod }\nmod_taken_again = { mod_taken = yes }\nrival_taken = { has_ascension_perk = ap_rival }");
        var viaTrigger = db.Perk("ap_mod")!;
        Assert.Equal(Truth.True, AscensionPerks.Offered(viaTrigger, db, Facts(perks: ["ap_mod"])));
        Assert.Equal(Truth.False, AscensionPerks.Offered(viaTrigger, db, Facts(perks: ["ap_mod", "ap_rival"])));
        var perk = db.Perk("ap_giver")!;
        Assert.Equal(Truth.True, AscensionPerks.Offered(perk, db, Facts(perks: ["ap_giver"])));
        Assert.Equal(Truth.False, AscensionPerks.Offered(perk, db, Facts(perks: ["ap_rival"])));
        Assert.Equal(Truth.False, AscensionPerks.Offered(perk, db, Facts(nomadic: true)));
        Assert.Null(AscensionPerks.Offered(perk, db, null));
        Assert.Equal(Truth.True, AscensionPerks.Offered(db.Perk("ap_plain")!, db, Facts()));
    }

    [Fact]
    public void Search_finds_names_keys_and_the_technologies_given()
    {
        var db = Build("ap_giver = { on_enabled = { give_technology = tech_b } }\nap_plain = { on_enabled = { give_technology = tech_c } }");
        string[] Find(string? text) => AscensionPerks.Search(db, text).Select(p => p.Key).ToArray();
        Assert.Equal(["ap_giver", "ap_plain"], Find(" "));
        Assert.Equal(["ap_plain"], Find("plAin"));
        Assert.Equal(["ap_giver"], Find("ap_g"));
        Assert.Equal(["ap_plain"], Find("gamma"));
        Assert.Empty(Find("nothing"));
    }
}
