using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>
/// Blocked term values, the full diplomatic weight switch and perk names of custom subject types: the settings model, the presets a term
/// value's possible excludes, which values can be blocked, the validator's errors and warnings, and the perk names.
/// </summary>
public class VassalBlockedTermsTests
{
    const string Basic = "resource_subsidies_basic";
    const string WeightTermsFile = "common/agreement_terms/20_naval.txt";
    const string WeightValuesFile = "common/agreement_term_values/20_diplomatic_weight.txt";
    const string ShapesFile = "common/agreement_term_values/30_shapes.txt";

    // The game's hidden naval capacity term and its value that gives most subjects -50% diplomatic weight, in the game's layout.
    const string WeightTerms = "naval_capacity = { term_type = discrete hidden = yes }";

    const string WeightValues = """
        naval_cap_unmodified = {
        	term = naval_capacity
        	possible = {
        		NOR = {
        			agreement_preset = preset_satrapy
        			agreement_preset = preset_relic_satrapy
        			agreement_preset = preset_luminarium
        			agreement_preset = preset_doctrinal_proxy
        		}
        	}

        	target_modifier = {
        		diplo_weight_mult = -0.5
        	}
        }
        """;

    // Shapes of possible: the game's joins_subject_wars_none (custom tooltips, one excluding a civic), mixed ones and ignored ones. Their term
    // isn't in the fixture, so none of them can be blocked.
    const string Shapes = """
        joins_subject_wars_none = {
        	term = joins_subject_wars
        	loyalty_change = -10

        	possible = {
        		custom_tooltip = {
        			fail_text = not_allowed_for_scholarium
        			NOT = {
        				agreement_preset = preset_scholarium
        			}
        		}
        		custom_tooltip = {
        			fail_text = not_allowed_for_protectorate
        			NOT = { agreement_preset = preset_protectorate }
        		}
        		custom_tooltip = {
        			fail_text = not_allowed_for_feudal_society
        			NOT = {
        				owner = { has_civic = civic_feudal_realm }
        			}
        		}
        	}
        }
        shape_mixed = {
        	term = shape_term
        	possible = {
        		NOT = { agreement_preset = Preset_Tributary }
        		custom_tooltip = { fail_text = not_allowed_for_tributary NOT = { agreement_preset = preset_tributary } }
        		NOR = { agreement_preset = preset_vassal agreement_preset = preset_guard }
        	}
        }
        shape_ignored = {
        	term = shape_term
        	possible = {
        		NOT = { agreement_preset = preset_vassal agreement_preset = preset_tributary }
        		NOT = { agreement_preset = preset_vassal is_ai = yes }
        		NOR = { agreement_preset = preset_vassal has_overlord_dlc = yes }
        		OR = { NOT = { agreement_preset = preset_vassal } }
        		AND = { NOT = { agreement_preset = preset_vassal } }
        		NOT = { OR = { agreement_preset = preset_vassal } }
        		agreement_preset = preset_guard
        	}
        	potential = { NOT = { agreement_preset = preset_protectorate } }
        }
        """;

    static MarketFixture Fixture(bool weight) =>
        weight
            ? VassalFixture.GameWithSpecialists().Base(WeightTermsFile, WeightTerms).Base(WeightValuesFile, MarketFixture.LfText(WeightValues))
                .Base(ShapesFile, MarketFixture.LfText(Shapes))
            : VassalFixture.GameWithSpecialists().Base(ShapesFile, MarketFixture.LfText(Shapes));

    // The synthetic game with specialists and the game's diplomatic weight value, with names and without; without that value; and the ethics
    // and this PC's modifier list (with and without it).
    static readonly VassalCatalog Game = Read(names: true, weight: true);
    static readonly VassalCatalog Files = Read(names: false, weight: true);
    static readonly VassalCatalog NoWeight = Read(names: true, weight: false);
    static readonly TechAddonCatalog Techs = ReadTechs(log: true);
    static readonly TechAddonCatalog NoLog = ReadTechs(log: false);

    static VassalCatalog Read(bool names, bool weight)
    {
        using var f = Fixture(weight);
        var catalog = f.VassalCatalog(names ? VassalFixture.Names() : null);
        Assert.Empty(f.Warnings);
        return catalog;
    }

    static TechAddonCatalog ReadTechs(bool log)
    {
        using var f = VassalFixture.GameWithSpecialists();
        return f.TechCatalog(null, log ? MarketFixture.LfText(VassalFixture.ModifiersLog) : null);
    }

    // A specialist type starting at all of Joins Overlord Wars, blocking a value of each of two terms (leaving each term a value), keeping its
    // full diplomatic weight and naming two perks.
    static SubjectType Ward() => new("preset_faz_ward", "Ward", "Guarded.", "", "GFX_diplomacy_status_is_vassal", "preset_vassal",
        Terms: new Dictionary<string, string> { ["joins_overlord_wars"] = "joins_overlord_wars_all" },
        Contribution: [new GroupRange(Basic, -0.3, 0.3)],
        Levels: new SubjectLevels("bulwark", Steps:
        [
            new SubjectLevel(Subject: [new Bonus("pop_happiness", 0.1)], SubjectPerk: "Shield Bearers"),
            new SubjectLevel(10, Overlord: [new Bonus("country_unity_produces_mult", 0.05)], OverlordPerk: "Shield Lords"),
        ]),
        Blocked: ["subject_cannot_expand", "joins_overlord_wars_none"],
        FullDiplomaticWeight: true);

    // ---- The settings model

    [Fact]
    public void Blocked_values_the_switch_and_perk_names_compare_by_value_with_blocked_values_in_order()
    {
        var type = Ward();
        var copy = type with
        {
            Blocked = type.Blocked!.ToArray(),
            Levels = type.Levels! with { Steps = type.Levels.Steps!.Select(s => s with { }).ToList() },
        };

        Assert.Equal(type, copy);
        Assert.Equal(type.GetHashCode(), copy.GetHashCode());
        Assert.Equal(type.Levels.Steps![0].GetHashCode(), copy.Levels!.Steps![0].GetHashCode());
        Assert.NotEqual(type, type with { Blocked = [.. type.Blocked!.Reverse()] });
        Assert.NotEqual(type, type with { Blocked = ["subject_cannot_expand"] });
        Assert.NotEqual(type, type with { Blocked = ["SUBJECT_CANNOT_EXPAND", "joins_overlord_wars_none"] });
        Assert.NotEqual(type, type with { FullDiplomaticWeight = false });
        Assert.NotEqual(type.Levels.Steps[0], type.Levels.Steps[0] with { SubjectPerk = "" });
        Assert.NotEqual(type.Levels.Steps[1], type.Levels.Steps[1] with { OverlordPerk = "Shield lords" });
        Assert.NotEqual(type.Levels.Steps[0].GetHashCode(), (type.Levels.Steps[0] with { SubjectPerk = "Other" }).GetHashCode());
        Assert.NotEqual(type.GetHashCode(), (type with { FullDiplomaticWeight = false }).GetHashCode());
        // An empty list is the same as none.
        Assert.Equal(type with { Blocked = null }, type with { Blocked = [] });
        Assert.Equal((type with { Blocked = null }).GetHashCode(), (type with { Blocked = [] }).GetHashCode());
    }

    [Fact]
    public void Blocked_values_the_switch_and_perk_names_round_trip()
    {
        using var tmp = new TempDir();
        var file = Path.Combine(tmp.Path, "addons.json");
        var settings = new AddonSettings(Enabled: true, VassalTerms: new VassalTermsSettings(Types: [Ward()]));

        AddonSettingsStore.Save(file, settings);
        var back = AddonSettingsStore.Load(file);

        Assert.Equal(settings, back);
        var type = Assert.Single(back.VassalTerms!.Types!);
        Assert.Equal(["subject_cannot_expand", "joins_overlord_wars_none"], type.Blocked!);
        Assert.True(type.FullDiplomaticWeight);
        Assert.Equal(("Shield Bearers", ""), (type.Levels!.Steps![0].SubjectPerk, type.Levels.Steps[0].OverlordPerk));
        Assert.Equal(("", "Shield Lords"), (type.Levels.Steps[1].SubjectPerk, type.Levels.Steps[1].OverlordPerk));
    }

    [Fact]
    public void Nulls_in_blocked_values_and_perk_names_are_dropped_on_load_and_missing_fields_take_the_defaults()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """
            { "Enabled": true, "VassalTerms": { "Types": [
                { "Key": "preset_faz_x", "Name": "X", "Description": "", "Flavor": "", "Icon": "GFX_x", "CopiedFrom": "",
                  "Blocked": [ null, "subject_cannot_expand", null ],
                  "Levels": { "Icon": "bulwark", "Steps": [ { "SubjectPerk": null, "OverlordPerk": null }, { "Years": 10, "SubjectPerk": "Named" } ] } },
                { "Key": "preset_faz_y", "Name": "Y", "Description": "", "Flavor": "", "Icon": "GFX_y", "CopiedFrom": "", "Blocked": [ null ] } ] } }
            """);

        var types = AddonSettingsStore.Load(file).VassalTerms!.Types!;

        Assert.Equal(["subject_cannot_expand"], types[0].Blocked!);
        Assert.False(types[0].FullDiplomaticWeight);
        Assert.Equal(("", ""), (types[0].Levels!.Steps![0].SubjectPerk, types[0].Levels!.Steps![0].OverlordPerk));
        Assert.Equal(("Named", ""), (types[0].Levels!.Steps![1].SubjectPerk, types[0].Levels!.Steps![1].OverlordPerk));
        Assert.Null(types[1].Blocked);
        Assert.False(types[1].FullDiplomaticWeight);
    }

    [Fact]
    public void Blank_blocked_values_are_dropped_on_load_as_blank_term_keys_are()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """
            { "Enabled": true, "VassalTerms": { "Types": [
                { "Key": "preset_faz_x", "Name": "X", "Description": "", "Flavor": "", "Icon": "GFX_x", "CopiedFrom": "",
                  "Blocked": [ "", "subject_cannot_expand", "  " ] },
                { "Key": "preset_faz_y", "Name": "Y", "Description": "", "Flavor": "", "Icon": "GFX_y", "CopiedFrom": "", "Blocked": [ " ", "" ] } ] } }
            """);

        var types = AddonSettingsStore.Load(file).VassalTerms!.Types!;

        Assert.Equal(["subject_cannot_expand"], types[0].Blocked!);
        Assert.Null(types[1].Blocked);
        Assert.DoesNotContain(Of(types[0]), i => i.Message.Contains("can't be blocked")); // no "can't be blocked" warning for an empty key
    }

    // ---- What a value's possible excludes

    [Fact]
    public void Not_allowed_for_reads_the_games_custom_tooltips_and_nor_and_a_plain_not()
    {
        IReadOnlyList<string> Of(string key) => Game.FindTermValue(key)!.NotAllowedFor;

        // The game's joins_subject_wars_none: a tooltip excluding a civic isn't about a preset.
        Assert.Equal(["preset_scholarium", "preset_protectorate"], Of("joins_subject_wars_none"));
        // The game's naval_cap_unmodified.
        Assert.Equal(["preset_satrapy", "preset_relic_satrapy", "preset_luminarium", "preset_doctrinal_proxy"], Of("naval_cap_unmodified"));
        // A plain NOT (on one line), in the fixture's subject_cannot_expand.
        Assert.Equal(["preset_tributary"], Of("subject_cannot_expand"));
        // All three together: each preset once, case as written first.
        Assert.Equal(["Preset_Tributary", "preset_vassal", "preset_guard"], Of("shape_mixed"));
    }

    [Fact]
    public void Not_allowed_for_ignores_other_shapes_potential_and_values_without_possible()
    {
        Assert.Empty(Game.FindTermValue("shape_ignored")!.NotAllowedFor);
        Assert.Empty(Game.FindTermValue("subject_is_not_protectorate")!.NotAllowedFor); // NOT in potential
        Assert.Empty(Game.FindTermValue("joins_overlord_wars_none")!.NotAllowedFor);
        Assert.Equal(Game.FindTermValue("joins_subject_wars_none")!.NotAllowedFor, Files.FindTermValue("joins_subject_wars_none")!.NotAllowedFor);
    }

    // ---- Which values can be blocked

    [Theory]
    [InlineData("subject_can_expand")]
    [InlineData("subject_cannot_expand")] // its possible excludes Tributary, which doesn't matter
    [InlineData("joins_overlord_wars_none")]
    [InlineData("subject_holdings_limit_1")]
    [InlineData("SUBJECT_CAN_EXPAND")]
    public void Values_of_terms_custom_types_set_can_be_blocked(string key) => Assert.True(VassalValidator.IsBlockable(Game, key));

    [Theory]
    [InlineData("subject_expand_guarded")]   // locked to a preset
    [InlineData("subject_loyalty_effects")]  // a hidden term's
    [InlineData("specialist_none")]          // a hidden term's
    [InlineData("naval_cap_unmodified")]     // a hidden term's
    [InlineData(Basic)]                      // a resource group
    [InlineData("joins_subject_wars_none")]  // its term isn't in the mod list
    [InlineData("made_up_value")]
    [InlineData("")]
    public void Other_values_cannot_be_blocked(string key) => Assert.False(VassalValidator.IsBlockable(Game, key));

    [Fact]
    public void The_values_that_can_be_blocked_are_the_term_choices_values()
    {
        var offered = VassalTermsView.TermChoices(Game).SelectMany(c => c.Values).Select(v => v.Key).Order(StringComparer.Ordinal);
        var blockable = Game.TermValues.Where(v => VassalValidator.IsBlockable(Game, v.Key)).Select(v => v.Key).Order(StringComparer.Ordinal);

        Assert.Equal(blockable, offered);
        Assert.Equal(["joins_overlord_wars_all", "joins_overlord_wars_none", "subject_can_expand", "subject_cannot_expand", "subject_holdings_limit_1"], offered);
    }

    // ---- Errors and warnings

    static IReadOnlyList<VassalIssue> Of(SubjectType type, VassalCatalog? catalog = null, TechAddonCatalog? techs = null) =>
        VassalValidator.Validate(type, new VassalTermsSettings(Types: [type]), catalog ?? Game, techs ?? Techs);

    static bool Built(SubjectType type, VassalCatalog catalog, TechAddonCatalog techs) =>
        VassalValidator.Buildable(new VassalTermsSettings(Types: [type]), catalog, techs).Types.Any(t => ReferenceEquals(t, type));

    // Exactly this error, on Terms, and the type is left out, with names and this PC's modifier list (first message) and without them (second).
    static void AssertError(SubjectType type, string named, string unnamed)
    {
        foreach (var (catalog, techs, message) in new[] { (Game, Techs, named), (Files, NoLog, unnamed) })
        {
            var error = Assert.Single(Of(type, catalog, techs), i => i.Level == TechIssueLevel.Error);
            Assert.Equal((nameof(SubjectType.Terms), message, null), (error.Field, error.Message, error.Group));
            Assert.False(Built(type, catalog, techs));
        }
    }

    // Ward with a starting value for every term it blocks values of.
    static SubjectType WardSet() => Ward() with
    {
        Terms = new Dictionary<string, string> { ["joins_overlord_wars"] = "joins_overlord_wars_all", ["subject_expand"] = "subject_can_expand" },
    };

    [Fact]
    public void A_type_blocking_values_and_keeping_its_full_diplomatic_weight_has_no_issues_and_is_built()
    {
        var type = WardSet();

        Assert.Empty(Of(type));
        Assert.True(Built(type, Game, Techs));
    }

    [Theory]
    [InlineData("subject_can_expand")]
    [InlineData("SUBJECT_CAN_EXPAND")]
    public void A_blocked_starting_value_is_an_error(string blocked)
    {
        var type = Ward() with
        {
            Terms = new Dictionary<string, string> { ["subject_expand"] = "subject_can_expand" },
            Blocked = [blocked],
        };

        AssertError(type, "Expansion: the starting value Expansion Permitted is blocked.", "subject_expand: the starting value subject_can_expand is blocked.");
    }

    [Fact]
    public void Blocking_every_value_of_a_term_is_an_error_counting_only_the_values_that_can_be_blocked()
    {
        // Expansion Guarded is locked to a preset, so it doesn't count; the type doesn't set Expansion.
        AssertError(Ward() with { Blocked = ["subject_cannot_expand", "subject_can_expand"] },
            "Expansion: every value is blocked.", "subject_expand: every value is blocked.");
        AssertError(Ward() with { Blocked = ["subject_holdings_limit_1"] },
            "subject_holdings_limit: every value is blocked.", "subject_holdings_limit: every value is blocked.");
    }

    [Theory]
    [InlineData("made_up_value")]
    [InlineData("subject_loyalty_effects")]
    [InlineData("subject_expand_guarded")]
    [InlineData(Basic)]
    public void A_blocked_value_that_cannot_be_blocked_is_a_warning_once_and_ignored(string key)
    {
        var type = WardSet() with { Blocked = [key, "subject_cannot_expand", key] };

        var warning = Assert.Single(Of(type));
        Assert.Equal((TechIssueLevel.Warning, nameof(SubjectType.Terms), key + " can't be blocked for custom types, so it's ignored."),
            (warning.Level, warning.Field, warning.Message));
        Assert.True(Built(type, Game, Techs));
        Assert.True(Built(type, Files, NoLog));
    }

    [Fact]
    public void The_switch_without_the_games_diplomatic_weight_value_in_the_mod_list_is_a_warning()
    {
        var warning = Assert.Single(Of(WardSet(), NoWeight));
        Assert.Equal((TechIssueLevel.Warning, nameof(SubjectType.FullDiplomaticWeight),
                "The game's −50% diplomatic weight for subjects (naval_cap_unmodified) isn't in the mod list, so the switch does nothing."),
            (warning.Level, warning.Field, warning.Message));
        Assert.True(Built(WardSet(), NoWeight, Techs));
        Assert.Empty(Of(WardSet() with { FullDiplomaticWeight = false }, NoWeight));
    }

    [Fact]
    public void The_switch_warns_too_when_the_games_diplomatic_weight_value_is_not_in_its_term()
    {
        using var f = VassalFixture.GameWithSpecialists().Base(WeightTermsFile, WeightTerms).Base(ShapesFile, MarketFixture.LfText(Shapes))
            .Base(WeightValuesFile, MarketFixture.LfText(WeightValues.Replace("term = naval_capacity", "term = joins_overlord_wars")));
        var elsewhere = f.VassalCatalog(VassalFixture.Names());

        var warning = Assert.Single(Of(WardSet(), elsewhere));
        Assert.Equal((TechIssueLevel.Warning, nameof(SubjectType.FullDiplomaticWeight)), (warning.Level, warning.Field));
        Assert.Contains("naval_cap_unmodified", warning.Message);
        Assert.Empty(Of(WardSet(), Game));
    }

    [Fact]
    public void A_term_with_blocked_values_but_no_starting_value_is_a_warning_once_per_term()
    {
        // Ward blocks values of Expansion and Joins Overlord Wars; a value listed twice still warns once.
        var type = Ward() with
        {
            Terms = null,
            Blocked = ["subject_cannot_expand", "SUBJECT_CANNOT_EXPAND", "joins_overlord_wars_none"],
        };

        var warnings = Of(type).Where(i => i.Message.Contains("values are blocked")).ToList();

        Assert.Equal(["Expansion: values are blocked but no starting value is set, so the game picks one.",
            "joins_overlord_wars: values are blocked but no starting value is set, so the game picks one."], warnings.Select(w => w.Message).Order().ToList());
        Assert.All(warnings, w => Assert.Equal((TechIssueLevel.Warning, nameof(SubjectType.Terms)), (w.Level, w.Field)));
        Assert.True(Built(type, Game, Techs));
    }

    [Fact]
    public void No_starting_value_warning_when_the_term_is_set_or_the_blocked_keys_cannot_be_blocked()
    {
        Assert.DoesNotContain(Of(WardSet()), i => i.Message.Contains("no starting value"));
        Assert.DoesNotContain(Of(WardSet() with { Terms = new Dictionary<string, string> { ["JOINS_OVERLORD_WARS"] = "joins_overlord_wars_all", ["Subject_Expand"] = "subject_can_expand" } }),
            i => i.Message.Contains("no starting value"));
        Assert.DoesNotContain(Of(Ward() with { Blocked = ["made_up_value", "naval_cap_unmodified", "subject_expand_guarded", Basic] }),
            i => i.Message.Contains("no starting value"));
    }

    // ---- Perk names

    [Fact]
    public void A_perk_is_named_by_its_level_else_gets_the_generated_name()
    {
        var type = Ward();
        SubjectType Named(string subject, string overlord) =>
            type with { Levels = type.Levels! with { Steps = [type.Levels.Steps![0] with { SubjectPerk = subject, OverlordPerk = overlord }, type.Levels.Steps[1]] } };

        Assert.Equal("Shield Bearers", VassalValidator.PerkName(type, 1, overlord: false));
        Assert.Equal("Ward Advisory I", VassalValidator.PerkName(type, 1, overlord: true));
        Assert.Equal("Ward Bonuses II", VassalValidator.PerkName(type, 2, overlord: false));
        Assert.Equal("Shield Lords", VassalValidator.PerkName(type, 2, overlord: true));
        Assert.Equal(("Trimmed", "Ward Advisory I"), (VassalValidator.PerkName(Named("  Trimmed ", " "), 1, false), VassalValidator.PerkName(Named("  Trimmed ", " "), 1, true)));
        // Levels the type hasn't, and a type without levels, get the generated name.
        Assert.Equal("Ward Bonuses III", VassalValidator.PerkName(type, 3, overlord: false));
        Assert.Equal("Ward Advisory II", VassalValidator.PerkName(type with { Levels = null }, 2, overlord: true));
    }
}
