using FazStellarisModmanager.Core.Conditions;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Saves;

namespace FazStellarisModmanager.Tests;

/// <summary>Conditions answered from <see cref="CountryStanding"/> and what the game files say (<see cref="ConditionData"/>).</summary>
public class ConditionStandingTests
{
    static HashSet<string> Set(params string[] items) => new(items, StringComparer.OrdinalIgnoreCase);

    static readonly CountryStanding Standing = new("psionic_01", IsNomadic: false,
        new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["my_var"] = 2, ["limit_var"] = 2.5 },
        ["robots_outlawed"], ["crisis_level_1", "crisis_level_2"], IsSubject: false, HasSubjects: true, InFederation: true,
        IsCustodian: true, IsEmperor: false, FounderClass: "MAM", ["think_tank_3"]);

    static EmpireFacts Facts(CountryStanding? standing, string type = "default") =>
        new(Set("tech_a"), Set("my_flag"), Set("global_one"), Set("ap_x", "ap_y"), Set(), Set(), Set(), null, null, type, Set("Utopia"), true,
            YearsPassed: 12, Standing: standing, Relics: Set("r_zro_crystal"), FounderTraits: Set("trait_psionic"), DaysPassed: 40);

    static readonly Dictionary<string, PdxBlock> Scripted = Blocks("""
        is_rocky = { is_archetype = LITHOID }
        is_furry = { is_species_class = MAM }
        has_two = { check_variable = { which = my_var value = 2 } }
        is_regular_empire = { is_country_type = default }
        """);

    // tech_free has no "Available when"; loop_a and loop_b ask for each other.
    static readonly Dictionary<string, PdxBlock> Potentials = Blocks("""
        tech_free = { }
        tech_met = { has_technology = tech_a }
        tech_unmet = { has_technology = nope }
        loop_a = { can_research_technology = loop_b }
        loop_b = { can_research_technology = loop_a }
        """);

    static Dictionary<string, PdxBlock> Blocks(string script) => ParadoxScriptParser.Parse(script).Entries
        .ToDictionary(e => e.Key, e => (PdxBlock)e.Value, StringComparer.OrdinalIgnoreCase);

    static readonly ConditionEvaluator Evaluator = new(new ConditionData(
        n => Scripted.GetValueOrDefault(n),
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["f"] = "my_flag", ["g"] = "global_one", ["other"] = "not_set", ["two"] = "2" },
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase) { ["psionic_01"] = Set("default_ship", "tiyanki"), ["bio_01"] = Set("bio_ship") },
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["MAM"] = "BIOLOGICAL", ["LITHOID"] = "LITHOID" },
        t => Potentials.GetValueOrDefault(t)));

    static ConditionNode Eval(string script, CountryStanding? standing, bool aboutEmpire = true, string type = "default") =>
        Evaluator.Evaluate(ParadoxScriptParser.Parse(script), Facts(standing, type), aboutEmpire);

    static Truth R(string script, CountryStanding? standing = null, bool aboutEmpire = true) => Eval(script, standing ?? Standing, aboutEmpire).Result;

    [Theory]
    [InlineData("exists = this")]
    [InlineData("exists = root")]
    [InlineData("exists = federation")]
    [InlineData("uses_ship_category = default_ship")]
    [InlineData("is_nomadic = no")]
    [InlineData("has_trait = trait_psionic")]
    [InlineData("is_variable_set = MY_VAR")]
    [InlineData("num_ascension_perks > 1")]
    [InlineData("num_ascension_perks = 2")]
    [InlineData("has_policy_flag = robots_outlawed")]
    [InlineData("has_relic = r_zro_crystal")]
    [InlineData("has_crisis_level = crisis_level_1")]
    [InlineData("is_subject = no")]
    [InlineData("is_overlord = yes")]
    [InlineData("is_galactic_custodian = yes")]
    [InlineData("is_galactic_emperor = no")]
    [InlineData("has_megastructure = think_tank_3")]
    [InlineData("is_pirate = no")]
    [InlineData("is_primitive = no")]
    [InlineData("days_passed > 30")]
    [InlineData("founder_species = { is_archetype = BIOLOGICAL }")]
    [InlineData("founder_species? = { is_species_class = MAM }")]
    [InlineData("founder_species ?= { is_species_class = MAM }")]
    [InlineData("owner_species = { has_trait = trait_psionic NOT = { is_archetype = LITHOID } }")]
    [InlineData("founder_species = { is_furry = yes is_rocky = no }")]
    [InlineData("founder_species = { has_global_flag = global_one }")]
    [InlineData("has_country_flag = @f")]
    [InlineData("has_global_flag = @g")]
    [InlineData("has_two = yes")]
    [InlineData("can_research_technology = tech_free")]
    [InlineData("can_research_technology = tech_met")]
    public void Met(string script)
    {
        Assert.Equal(Truth.True, R(script));
        Assert.Equal(Truth.False, R($"NOT = {{ {script} }}"));
    }

    [Theory]
    [InlineData("exists = overlord")]
    [InlineData("uses_ship_category = bio_ship")]
    [InlineData("is_nomadic = yes")]
    [InlineData("has_trait = trait_lithoid")]
    [InlineData("is_variable_set = missing")]
    [InlineData("num_ascension_perks > 2")]
    [InlineData("has_policy_flag = robots_allowed")]
    [InlineData("has_relic = r_toxic_god")]
    [InlineData("has_crisis_level = crisis_level_3")]
    [InlineData("is_subject = yes")]
    [InlineData("is_overlord = no")]
    [InlineData("is_galactic_custodian = no")]
    [InlineData("is_galactic_emperor = yes")]
    [InlineData("has_megastructure = think_tank_ruined")]
    [InlineData("is_pirate = yes")]
    [InlineData("is_primitive = yes")]
    [InlineData("days_passed = 0")]
    [InlineData("founder_species = { is_archetype = LITHOID }")]
    [InlineData("founder_species = { is_species_class = PLANT }")]
    [InlineData("founder_species = { has_trait = trait_lithoid }")]
    [InlineData("has_country_flag = @other")]
    [InlineData("can_research_technology = tech_unmet")]
    public void Not_met(string script) => Assert.Equal(Truth.False, R(script));

    [Theory]
    [InlineData("exists = owner")]
    [InlineData("exists = event_target:x")]
    [InlineData("num_ascension_perks > @missing")]
    [InlineData("has_country_flag = @missing")]
    [InlineData("has_policy_flag = @missing")]
    [InlineData("founder_species = { has_technology = tech_a }")]     // a species has no technologies
    [InlineData("founder_species = { num_ascension_perks > 1 }")]
    [InlineData("founder_species = { check_variable = { which = my_var value = 2 } }")]
    [InlineData("founder_species = { has_something = yes }")]
    [InlineData("is_archetype = BIOLOGICAL")]                          // only asked of a species
    [InlineData("can_research_technology = tech_unknown")]
    [InlineData("can_research_technology = loop_a")]
    [InlineData("overlord = { is_nomadic = no }")]
    [InlineData("has_menace_perk = menp_x")]
    public void Undecided(string script) => Assert.Equal(Truth.Unknown, R(script));

    [Fact]
    public void What_the_files_do_not_say_is_undecided()
    {
        Assert.Equal(Truth.Unknown, R("uses_ship_category = bio_ship", Standing with { GraphicalCulture = null }));
        Assert.Equal(Truth.Unknown, R("uses_ship_category = bio_ship", Standing with { GraphicalCulture = "modded_01" }));
        Assert.Equal(Truth.True, R("uses_ship_category = bio_ship", Standing with { GraphicalCulture = "bio_01" }));
        Assert.Equal(Truth.Unknown, R("founder_species = { is_archetype = BIOLOGICAL }", Standing with { FounderClass = "MODDED" }));
        // The founder species could not be read: nothing is said about it.
        var unread = Standing with { FounderClass = null };
        Assert.Equal(Truth.Unknown, R("founder_species = { is_species_class = MAM }", unread));
        Assert.Equal(Truth.Unknown, R("founder_species = { has_trait = trait_lithoid }", unread));
        Assert.Equal(Truth.Unknown, R("has_trait = trait_lithoid", unread));
    }

    [Fact]
    public void Pirates_and_primitives_are_country_types()
    {
        Assert.Equal(Truth.True, Eval("is_pirate = yes is_primitive = no", Standing, type: "pirate").Result);
        Assert.Equal(Truth.True, Eval("is_primitive = yes is_pirate = no", Standing, type: "primitive").Result);
    }

    [Theory]
    [InlineData("check_variable = { which = my_var value >= 2 }", Truth.True, "now 2")]
    [InlineData("check_variable = { which = limit_var value < 2 }", Truth.False, "now 2.5")]
    [InlineData("check_variable = { which = my_var value > @two }", Truth.False, "now 2")]
    [InlineData("check_variable = { which = my_var value < limit_var }", Truth.True, "now 2")]
    [InlineData("check_variable = { which = missing value < 1 }", Truth.Unknown, "not set yet")]
    [InlineData("check_variable = { which = my_var value < missing }", Truth.Unknown, "now 2")]
    [InlineData("check_variable = { which = my_var value < @missing }", Truth.Unknown, "now 2")]
    [InlineData("check_variable = { which = from.my_var value >= 2 }", Truth.Unknown, null)]
    [InlineData("check_variable = { which = my_var }", Truth.Unknown, null)]
    public void Variables_are_compared_and_shown(string script, Truth expected, string? note)
    {
        var node = Assert.Single(Eval(script, Standing).Children);
        Assert.Equal(expected, node.Result);
        Assert.Equal(note, node.Note);
    }

    [Fact]
    public void A_checked_variable_is_one_line()
    {
        var node = Assert.Single(Eval("check_variable = { which = my_var value >= 2 }", Standing).Children);
        Assert.Equal("check_variable = { which = my_var value >= 2 }", node.Text);
        Assert.Empty(node.Children);
        Assert.Equal("now 2", Eval("num_ascension_perks > 5", Standing).Children[0].Note);
    }

    const string Yes = "always = yes", No = "always = no", Maybe = "some_trigger = yes";

    [Theory]
    [InlineData($"if = {{ limit = {{ {Yes} }} {Yes} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {Yes} }} {No} }}", Truth.False)]
    [InlineData($"if = {{ limit = {{ {Yes} }} {Maybe} }}", Truth.Unknown)]
    [InlineData($"if = {{ limit = {{ {No} }} {No} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {No} }} {Yes} }} else = {{ {No} }}", Truth.False)]
    [InlineData($"if = {{ limit = {{ {Yes} }} {Yes} }} else = {{ {No} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {No} }} {No} }} else_if = {{ limit = {{ {Yes} }} {Yes} }} else = {{ {No} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {No} }} {No} }} else_if = {{ limit = {{ {No} }} {No} }} else = {{ {Yes} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {Maybe} }} {Yes} }} else = {{ {No} }}", Truth.Unknown)]
    [InlineData($"if = {{ limit = {{ {Maybe} }} {Yes} }} else = {{ {Yes} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {Maybe} }} {No} }} else = {{ {No} }}", Truth.False)]
    [InlineData($"if = {{ limit = {{ {Maybe} }} {No} }}", Truth.Unknown)]            // nothing is asked when the limit doesn't hold
    [InlineData($"if = {{ limit = {{ {Maybe} }} {Yes} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {Maybe} }} {Yes} }} else_if = {{ limit = {{ {Yes} }} {Yes} }} else = {{ {No} }}", Truth.True)]
    [InlineData($"if = {{ {Yes} }}", Truth.Unknown)]                                  // no limit
    [InlineData($"else = {{ {Yes} }}", Truth.Unknown)]
    // An else_if without a limit (the game has some) may or may not be asked.
    [InlineData($"if = {{ limit = {{ {Yes} }} {No} }} else_if = {{ {Yes} }}", Truth.False)]
    [InlineData($"if = {{ limit = {{ {No} }} {No} }} else_if = {{ {Yes} }}", Truth.True)]
    [InlineData($"if = {{ limit = {{ {No} }} {Yes} }} else_if = {{ {No} }}", Truth.Unknown)]
    // Not written like this today: what the game does with it isn't known.
    [InlineData($"if = {{ limit = {{ {No} }} {Yes} else = {{ {No} }} }}", Truth.Unknown)]
    [InlineData($"if = {{ limit = {{ {No} }} {Yes} }} else = {{ limit = {{ {Yes} }} {Yes} }}", Truth.Unknown)]
    [InlineData($"if = {{ limit = {{ {No} }} {Yes} }} {Yes} else = {{ {Yes} }}", Truth.Unknown)]
    [InlineData($"OR = {{ {No} if = {{ limit = {{ {Yes} }} {No} }} else = {{ {Yes} }} }}", Truth.False)]
    public void The_branch_whose_limit_holds_decides(string script, Truth expected) => Assert.Equal(expected, R(script));

    [Fact]
    public void Branches_say_when_they_do_not_apply()
    {
        var node = Assert.Single(Eval($"if = {{ limit = {{ {No} }} {Yes} }} else = {{ {No} }}", Standing).Children);
        Assert.Equal("if / else", node.Text);
        Assert.Equal(["if", "else"], node.Children.Select(c => c.Text));
        Assert.Equal(["doesn't apply", null], node.Children.Select(c => c.Note));
        Assert.Equal(["limit", "always = yes"], node.Children[0].Children.Select(c => c.Text));

        var single = Assert.Single(Eval($"if = {{ limit = {{ {No} }} {No} }}", Standing).Children);
        Assert.Equal(("if", Truth.True, "doesn't apply"), (single.Text, single.Result, single.Note));
    }

    [Fact]
    public void An_unusual_if_still_shows_every_branch()
    {
        var node = Assert.Single(Eval($"if = {{ {Yes} }} else = {{ {No} }}", Standing).Children);
        Assert.Equal(("if / else", Truth.Unknown), (node.Text, node.Result));
        Assert.Equal(["if", "else"], node.Children.Select(c => c.Text));
        Assert.Equal("always = no", node.Children[1].Children.Single().Text);
    }

    [Theory]
    [InlineData("food", "= 0", Truth.True)]
    [InlineData("food", "> 0", Truth.False)]
    [InlineData("alloys", "> 0", Truth.True)]
    [InlineData("alloys", "= 0", Truth.False)]
    [InlineData("alloys", "> 5", Truth.Unknown)]       // only whether anything is spent is certain
    [InlineData("energy", "> 0", Truth.Unknown)]       // only a monthly trade: not certain that it counts
    public void Spending_comes_from_the_budget(string resource, string compare, Truth expected)
    {
        var budget = new CountryBudget([], [new BudgetLine("ships", "alloys", 10), new BudgetLine("monthly_trades", "alloys", 3),
            new BudgetLine("monthly_trades", "energy", 4), new BudgetLine("ships", "food", 0)]);
        var script = ParadoxScriptParser.Parse($"resource_expenses_compare = {{ resource = {resource} value {compare} }}");
        Assert.Equal(expected, Evaluator.Evaluate(script, Facts(Standing) with { Budget = budget }).Result);
        // The host doesn't share resources, or the condition is asked of a planet.
        Assert.Equal(Truth.Unknown, Evaluator.Evaluate(script, Facts(Standing)).Result);
        Assert.Equal(Truth.Unknown, Evaluator.Evaluate(script, Facts(Standing) with { Budget = budget }, aboutEmpire: false).Result);
    }

    public static TheoryData<string> New() => new(
        "exists = this", "exists = federation", "uses_ship_category = default_ship", "is_nomadic = no", "has_trait = trait_psionic",
        "is_variable_set = my_var", "check_variable = { which = my_var value = 2 }", "num_ascension_perks > 1", "has_policy_flag = robots_outlawed",
        "has_relic = r_zro_crystal", "has_crisis_level = crisis_level_1", "is_subject = no", "is_overlord = yes", "is_galactic_custodian = yes",
        "is_galactic_emperor = no", "has_megastructure = think_tank_3", "is_pirate = no", "is_primitive = no", "days_passed > 30",
        "founder_species = { is_archetype = BIOLOGICAL }", "has_country_flag = @f", "can_research_technology = tech_met",
        "if = { limit = { always = yes } always = yes }");

    [Theory]
    [MemberData(nameof(New))]
    public void New_answers_need_the_standing_and_an_empire(string script)
    {
        Assert.Equal(Truth.True, R(script));
        // An older host sends no standing.
        Assert.Equal(Truth.Unknown, Eval(script, null).Result);
        // A planet or leader event asks this about the planet or leader.
        Assert.Equal(Truth.Unknown, R(script, aboutEmpire: false));
    }

    [Fact]
    public void Everything_else_is_answered_as_before()
    {
        const string old = "has_technology = tech_a has_country_flag = my_flag has_global_flag = global_one years_passed > 10 is_regular_empire = yes";
        Assert.Equal(Truth.True, R(old));
        Assert.Equal(Truth.True, Eval(old, null).Result);
        Assert.Equal(Truth.True, R(old, aboutEmpire: false));
        // Undecided blocks look as they did.
        var node = Assert.Single(Eval("check_variable = { which = my_var value = 2 }", Standing, aboutEmpire: false).Children);
        Assert.Equal("check_variable", node.Text);
        Assert.Equal(["which = my_var", "value = 2"], node.Children.Select(c => c.Text));
    }

    [Fact]
    public void Facts_hold_the_standing_the_founder_and_the_date()
    {
        var c = new SaveCountry(0, "default", null, new Dictionary<string, string>(), null, null, 1, 0, 0, 0, 0, 0, 0, 0, null, [], [],
            new CountryHoldings([], null, null, [], [], [], [], ["r_a"], []), new CountryRoster([], [], [], ["trait_x"]), Budget: new CountryBudget([], []), Standing: Standing with { Variables = new Dictionary<string, double> { ["Mixed_Case"] = 7 } });
        var f = EmpireFacts.From(c, new GameSnapshot("n", "2201.02.11", "v", "p", DateTime.UtcNow, [], [c]), true);
        Assert.Equal("psionic_01", f.Standing!.GraphicalCulture);
        Assert.Equal(7, f.Standing.Variables["mixed_case"]);     // names ignore case, also in data received in a session
        Assert.Contains("R_A", f.Relics!);
        Assert.Same(c.Budget, f.Budget);
        Assert.Contains("TRAIT_X", f.FounderTraits!);
        Assert.Equal(360 + 30 + 10, f.DaysPassed);     // the game's months have 30 days
        Assert.Null(EmpireFacts.DaysSinceStart("2201"));
        Assert.Null(EmpireFacts.DaysSinceStart(null));
    }
}
