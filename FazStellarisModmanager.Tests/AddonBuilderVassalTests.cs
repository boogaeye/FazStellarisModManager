using System.Text;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>Faz Addons' Vassal Terms files: custom subject types and resource groups, and the edits of the game's own.</summary>
public class AddonBuilderVassalTests
{
    static readonly string Lf = MarketFixture.Lf;
    static readonly string Crlf = MarketFixture.Crlf;
    static readonly string Tab = ((char)9).ToString();
    static readonly string Q = ((char)34).ToString();

    internal const string Basic = "resource_subsidies_basic";
    internal const string Advanced = "resource_subsidies_advanced";
    internal const string Strategic = "resource_subsidies_strategic";
    internal const string Rare = "resource_subsidies_faz_rare";
    internal const string MoreValuesFile = "common/agreement_term_values/01_more_values.txt";

    // The base game's terms in the game's order, and the values and the icon the mockup's example uses.
    internal const string Terms = """
        specialist_type = { term_type = specialist_type hidden = yes }
        subject_integration = { term_type = discrete }
        subject_diplomacy = { term_type = discrete }
        subject_expand = { term_type = discrete }
        resource_subsidies = { term_type = resource }
        joins_overlord_wars = { term_type = discrete }
        joins_subject_wars = { term_type = discrete }
        subject_holdings_limit = { term_type = discrete_number }
        subject_sensors = { term_type = discrete }
        subject_ideology = { term_type = discrete }
        protectorate = { term_type = discrete hidden = yes }
        subject_loyalty = { term_type = discrete hidden = yes }
        """;

    internal const string MoreValues = """
        subject_can_be_integrated = { term = subject_integration }
        subject_can_not_be_integrated = { term = subject_integration }
        subject_can_do_diplomacy_but_not_vote = { term = subject_diplomacy }
        subject_can_expand_with_tithe = { term = subject_expand }
        joins_subject_wars_defensive = { term = joins_subject_wars }
        subject_holdings_limit_2 = { term = subject_holdings_limit }
        subject_gets_sensors = { term = subject_sensors }
        subject_ideological_freedom = { term = subject_ideology }
        """;

    internal const string MoreSprites = """
        spriteTypes = {
        	spriteType = {
        		name = "GFX_diplomacy_status_is_satrapy"
        		texturefile = "gfx/interface/icons/diplomacy/diplomacy_issatrapy.dds"
        	}
        }
        """;

    static readonly string Values = MarketFixture.LfText(VassalFixture.Values);
    static readonly string Presets = MarketFixture.LfText(VassalFixture.Presets);

    static MarketFixture Game() => VassalFixture.Game()
        .Base(VassalFixture.TermsFile, MarketFixture.LfText(Terms))
        .Base(VassalFixture.ValuesFile, Values)
        .Base(VassalFixture.PresetsFile, Presets)
        .Base(MoreValuesFile, MarketFixture.LfText(MoreValues))
        .Base("interface/more_diplomacy.gfx", MarketFixture.LfText(MoreSprites));

    // The game as Apply reads it (files only) and as the Addons tab does (with names).
    static readonly VassalCatalog Files = Read(names: false);
    static readonly VassalCatalog Named = Read(names: true);

    static VassalCatalog Read(bool names)
    {
        using var f = Game();
        return f.VassalCatalog(names ? VassalFixture.Names() : null);
    }

    static AddonOutput Build(VassalTermsSettings vassal, VassalCatalog? catalog = null) =>
        AddonBuilder.Build(new AddonCatalogs(MarketCatalog.Empty, TechAddonCatalog.Empty, catalog ?? Files),
            new AddonSettings(Enabled: true, VassalTerms: vassal), "Cepheus v4.5.2");

    static string Text(AddonOutput output, string path) => Encoding.UTF8.GetString(output.Get(path)!);

    static string Utf8WithBom(AddonOutput output, string path)
    {
        var bytes = output.Get(path)!;
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        return Encoding.UTF8.GetString(bytes[3..]);
    }

    static string Replaced(string text, params (string From, string To)[] edits) =>
        edits.Aggregate(text, (t, e) =>
        {
            Assert.Equal(1, (t.Length - t.Replace(e.From, "").Length) / e.From.Length);
            return t.Replace(e.From, e.To);
        });

    // One appended range line, as in the game's term values file.
    static string Line(string value, string preset) => Tab + Tab + "modifier = { set = " + value + " agreement_preset = " + preset + " } # Faz Addons" + Lf;

    // The mockup's example: a Mining Concession copied from Tributary, and a Rare group shown for it and for Vassal. The terms are listed out of
    // order on purpose.
    internal static readonly SubjectType Mining = new("preset_faz_mining_concession", "Mining Concession",
        "The subject keeps its sovereignty but its mines answer to the overlord.", "Ore flows upward; protection flows down.",
        "GFX_diplomacy_status_is_satrapy", "preset_tributary",
        Terms: new Dictionary<string, string>
        {
            ["subject_ideology"] = "subject_ideological_freedom",
            ["joins_overlord_wars"] = "joins_overlord_wars_none",
            ["subject_integration"] = "subject_can_not_be_integrated",
            ["subject_sensors"] = "subject_gets_sensors",
            ["subject_diplomacy"] = "subject_can_do_diplomacy_but_not_vote",
            ["subject_holdings_limit"] = "subject_holdings_limit_2",
            ["subject_expand"] = "subject_can_expand_with_tithe",
            ["joins_subject_wars"] = "joins_subject_wars_defensive",
        },
        Contribution: [new(Basic, 0.15, 0.6, 0.3), new(Advanced, 0, 0.3), new(Strategic, 0.15, 0.75, 0.45), new(Rare, 0, 0.5, 0.25)],
        RequirementsFrom: "preset_tributary", OverlordWeight: 60, SubjectWeight: 40);

    internal static readonly ResourceGroup RareGroup = new(Rare, "Rare", ["sr_zro", "sr_dark_matter", "sr_living_metal", "nanites"],
        Weight: 2, BaseMin: 0, BaseMax: 0, ShownFor: ["preset_faz_mining_concession", "preset_vassal"]);

    static VassalTermsSettings Example() => new(Types: [Mining], Groups: [RareGroup]);

    internal static readonly string MiningText = MarketFixture.LfText("""
        preset_faz_mining_concession = {
        	icon = "GFX_diplomacy_status_is_satrapy"
        	term_data = {
        		discrete_terms = {
        			{ key = subject_integration value = subject_can_not_be_integrated }
        			{ key = subject_diplomacy value = subject_can_do_diplomacy_but_not_vote }
        			{ key = subject_expand value = subject_can_expand_with_tithe }
        			{ key = joins_overlord_wars value = joins_overlord_wars_none }
        			{ key = joins_subject_wars value = joins_subject_wars_defensive }
        			{ key = subject_holdings_limit value = subject_holdings_limit_2 }
        			{ key = subject_sensors value = subject_gets_sensors }
        			{ key = subject_ideology value = subject_ideological_freedom }
        			{ key = specialist_type value = specialist_none }
        			{ key = subject_loyalty value = subject_loyalty_effects }
        			{ key = protectorate value = subject_is_not_protectorate }
        		}
        		resource_terms = {
        			{ key = resource_subsidies_basic value = 0.3 }
        			{ key = resource_subsidies_strategic value = 0.45 }
        			{ key = resource_subsidies_faz_rare value = 0.25 }
        		}
        	}
        	overlord_weight = { base = 60 }
        	subject_weight = { base = 40 }
        	potential = {
        		always = yes
        	}
        }
        """) + Lf;

    static readonly string RareText = MarketFixture.LfText("""
        resource_subsidies_faz_rare = {
        	term = resource_subsidies
        	resources = { sr_zro sr_dark_matter sr_living_metal nanites }
        	subsidy_multiplier = 2
        	subsidy_monthly_multiplier = 5
        	potential = {
        		OR = { agreement_preset = preset_faz_mining_concession agreement_preset = preset_vassal }
        	}
        	resource_min = {
        		base = 0
        		modifier = { set = 0 agreement_preset = preset_faz_mining_concession }
        	}
        	resource_max = {
        		base = 0
        		modifier = { set = 0.5 agreement_preset = preset_faz_mining_concession }
        	}
        }
        """) + Lf;

    // The game's term values file with the example's ranges appended: Mining Concession's own, and 0 to 0 where it has none (Unity, which has
    // no ranges of its own, gets them as new blocks).
    static readonly string ExampleValues = MarketFixture.LfText("""
        specialist_none = { term = specialist_type }
        specialist_guard = {
        	term = specialist_type
        	potential = { agreement_preset = preset_guard }
        }
        subject_can_expand = { term = subject_expand }
        subject_cannot_expand = {
        	term = subject_expand
        	possible = { NOT = { agreement_preset = preset_tributary } }
        	potential = { has_overlord_dlc = yes }
        }
        subject_expand_guarded = {
        	term = subject_expand
        	potential = { OR = { agreement_preset = preset_guard has_overlord_dlc = no } }
        }
        joins_overlord_wars_none = { term = joins_overlord_wars }
        joins_overlord_wars_all = { term = joins_overlord_wars }
        subject_holdings_limit_1 = { term = subject_holdings_limit }
        subject_is_not_protectorate = {
        	term = protectorate
        	potential = { NOT = { agreement_preset = preset_protectorate } }
        }
        subject_is_protectorate = {
        	term = protectorate
        	potential = { agreement_preset = preset_protectorate }
        }
        subject_loyalty_effects = { term = subject_loyalty }

        @subsidy_minimum = -0.75
        @subsidy_maximum = 0.75
        @multiplier_basic = 0.5
        @factor_1 = 0.30
        @factor_2_neg = -0.45

        resource_subsidies_basic = {
        	term = resource_subsidies
        	resources = {
        		energy
        		minerals
        		food
        	}
        	subsidy_multiplier = @multiplier_basic
        	subsidy_monthly_multiplier = 5

        	resource_min = {
        		base = @subsidy_minimum
        		modifier = {
        			set = @factor_1
        			OR = {
        				agreement_preset = preset_tributary
        				agreement_preset = preset_subsidiary
        			}
        		}
        		modifier = {
        			set = @factor_2_neg
        			agreement_preset = preset_vassal
        		}
        		modifier = { set = 0.15 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	}
        	resource_max = {
        		base = @subsidy_maximum
        		modifier = {
        			set = -0.3
        			agreement_preset = preset_guard
        		}
        		modifier = {
        			set = -0.45
        			agreement_preset = preset_guard
        			specialist_tier = 2
        		}
        		modifier = {
        			set = 0.45
        			OR = {
        				agreement_preset = preset_vassal
        				agreement_preset = preset_protectorate
        			}
        		}
        		modifier = { set = 0.6 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	}
        }

        resource_subsidies_advanced = {
        	term = resource_subsidies
        	resources = { alloys consumer_goods }
        	subsidy_multiplier = 0.5
        	resource_min = {
        		base = -0.75
        		modifier = { set = 0 }
        		modifier = { set = -0.3 agreement_preset = preset_vassal }
        		modifier = { set = 0 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	}
        	resource_max = {
        		modifier = { set = 0.6 has_country_flag = rich }
        		modifier = { set = 0.3 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	}
        }

        resource_subsidies_strategic = {
        	term = resource_subsidies
        	resources = { volatile_motes exotic_gases rare_crystals }
        	subsidy_multiplier = 1.5
        	resource_min = { base = @subsidy_minimum
        		modifier = { set = 0.15 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	}
        	resource_max = { base = @subsidy_maximum
        		modifier = { set = 0.75 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	}
        }

        resource_subsidies_unity = {
        	term = resource_subsidies
        	resources = { unity }
        	potential = { agreement_preset = preset_purger }
        	resource_min = { # Faz Addons
        		modifier = { set = 0 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	} # Faz Addons
        	resource_max = { # Faz Addons
        		modifier = { set = 0 agreement_preset = preset_faz_mining_concession } # Faz Addons
        	} # Faz Addons
        }
        """);

    static readonly string ExampleLocalisation = MarketFixture.LfText("""
        l_english:
         preset_faz_mining_concession:0 "Mining Concession"
         preset_faz_mining_concession_desc:0 "The subject keeps its sovereignty but its mines answer to the overlord."
         preset_faz_mining_concession_flavor_desc:0 "Ore flows upward; protection flows down."
         resource_subsidies_faz_rare:0 "Rare"
        """) + Lf;

    [Fact]
    public void The_mockups_example_is_built_into_the_new_files_and_the_games_term_values_file()
    {
        var output = Build(Example());

        Assert.True(output.HasChanges);
        Assert.Equal(["README.txt", AddonBuilder.VassalPresetsPath, VassalFixture.ValuesFile, AddonBuilder.VassalGroupsPath, "descriptor.mod",
            AddonBuilder.VassalLocalisationPath], output.Files.Select(f => f.Path));
        Assert.Equal(MiningText, Text(output, AddonBuilder.VassalPresetsPath));
        Assert.Equal(RareText, Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Equal(ExampleValues, Text(output, VassalFixture.ValuesFile));
        Assert.Equal(ExampleLocalisation, Utf8WithBom(output, AddonBuilder.VassalLocalisationPath));
        Assert.False(output.Get(AddonBuilder.VassalPresetsPath)!.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        Assert.Contains("Faz Addons", Text(output, "README.txt"));
    }

    // A second type without terms or contribution defaults, hidden from players and the AI, copying Vassal's requirements (several lines, with
    // a file variable).
    static readonly SubjectType Outpost = new("preset_faz_outpost", "Outpost", "", "", "GFX_diplomacy_status_is_vassal", "preset_vassal",
        Contribution: [new(Strategic, -0.75, 0.75)], RequirementsFrom: "preset_vassal", PlayersCanPick: false, AiProposes: false,
        OverlordWeight: 10, SubjectWeight: 0);

    static readonly string OutpostText = MarketFixture.LfText("""
        preset_faz_outpost = {
        	icon = "GFX_diplomacy_status_is_vassal"
        	term_data = {
        		discrete_terms = {
        			{ key = specialist_type value = specialist_none }
        			{ key = subject_loyalty value = subject_loyalty_effects }
        			{ key = protectorate value = subject_is_not_protectorate }
        		}
        	}
        	overlord_weight = { base = 10 }
        	subject_weight = { base = 0 }
        	hidden = yes
        	should_ai_use_for_proposals = no
        	potential = {
        		from = { is_megacorp = no }
        		tech_unlocked_ratio = { who = from ratio >= 0.4 }
        	}
        }
        """) + Lf;

    // Two types, changes to Vassal (with a default in the custom group) and Tributary (its default as in the game), and changes to two
    // built-in groups.
    static VassalTermsSettings Everything() => new(
        Types: [Mining, Outpost],
        BaseTypeEdits: [new("preset_vassal", [new(Basic, -0.3, 0.6, 0.1), new(Rare, 0, 0.25, 0.1)]), new("preset_tributary", [new(Basic, 0.15, 0.75, 0.3)])],
        Groups: [RareGroup],
        BaseGroupEdits: [new(Basic, ["energy", "minerals"]), new(Strategic, Weight: 1.25)]);

    [Fact]
    public void Built_in_groups_are_edited_in_place_and_every_other_byte_stays_the_same()
    {
        var output = Build(Everything());

        string T(int n) => string.Concat(Enumerable.Repeat(Tab, n));
        var expected = Replaced(Values,
            (T(1) + "resources = {" + Lf + T(2) + "energy" + Lf + T(2) + "minerals" + Lf + T(2) + "food" + Lf + T(1) + "}",
                T(1) + "resources = {" + Lf + T(2) + "energy minerals" + Lf + T(1) + "}"),
            (T(3) + "agreement_preset = preset_vassal" + Lf + T(2) + "}" + Lf,
                T(3) + "agreement_preset = preset_vassal" + Lf + T(2) + "}" + Lf
                + Line("-0.3", "preset_vassal") + Line("0.15", "preset_tributary") + Line("0.15", Mining.Key) + Line("0", Outpost.Key)),
            ("agreement_preset = preset_protectorate" + Lf + T(3) + "}" + Lf + T(2) + "}" + Lf,
                "agreement_preset = preset_protectorate" + Lf + T(3) + "}" + Lf + T(2) + "}" + Lf
                + Line("0.6", "preset_vassal") + Line("0.75", "preset_tributary") + Line("0.6", Mining.Key) + Line("0", Outpost.Key)),
            (T(2) + "modifier = { set = -0.3 agreement_preset = preset_vassal }" + Lf,
                T(2) + "modifier = { set = -0.3 agreement_preset = preset_vassal }" + Lf + Line("0", Mining.Key) + Line("0", Outpost.Key)),
            (T(2) + "modifier = { set = 0.6 has_country_flag = rich }" + Lf,
                T(2) + "modifier = { set = 0.6 has_country_flag = rich }" + Lf + Line("0.3", Mining.Key) + Line("0", Outpost.Key)),
            ("subsidy_multiplier = 1.5", "subsidy_multiplier = 1.25"),
            ("resource_min = { base = @subsidy_minimum }",
                "resource_min = { base = @subsidy_minimum" + Lf + Line("0.15", Mining.Key) + Line("-0.75", Outpost.Key) + T(1) + "}"),
            ("resource_max = { base = @subsidy_maximum }",
                "resource_max = { base = @subsidy_maximum" + Lf + Line("0.75", Mining.Key) + Line("0.75", Outpost.Key) + T(1) + "}"),
            (T(1) + "potential = { agreement_preset = preset_purger }" + Lf + "}",
                T(1) + "potential = { agreement_preset = preset_purger }" + Lf
                + T(1) + "resource_min = { # Faz Addons" + Lf + Line("0", Mining.Key) + Line("0", Outpost.Key) + T(1) + "} # Faz Addons" + Lf
                + T(1) + "resource_max = { # Faz Addons" + Lf + Line("0", Mining.Key) + Line("0", Outpost.Key) + T(1) + "} # Faz Addons" + Lf
                + "}"));
        Assert.Equal(expected, Text(output, VassalFixture.ValuesFile));
        Assert.Null(output.Get(MoreValuesFile)); // it holds no group
    }

    [Fact]
    public void Built_in_types_appear_in_the_custom_groups_and_their_changed_defaults_in_the_games_presets_file()
    {
        var output = Build(Everything());

        string T(int n) => string.Concat(Enumerable.Repeat(Tab, n));
        Assert.Contains(MarketFixture.LfText("""
            	resource_min = {
            		base = 0
            		modifier = { set = 0 agreement_preset = preset_vassal }
            		modifier = { set = 0 agreement_preset = preset_faz_mining_concession }
            	}
            	resource_max = {
            		base = 0
            		modifier = { set = 0.25 agreement_preset = preset_vassal }
            		modifier = { set = 0.5 agreement_preset = preset_faz_mining_concession }
            	}
            """), Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Equal(MiningText + Lf + OutpostText, Text(output, AddonBuilder.VassalPresetsPath));
        Assert.Equal(Replaced(Presets, (T(2) + "}" + Lf + T(1) + "}" + Lf + T(1) + "overlord_weight = { base = 100 }",
                T(2) + "}" + Lf + T(2) + "resource_terms = {" + Lf + T(3) + "{ key = resource_subsidies_basic value = 0.1 }" + Lf
                + T(3) + "{ key = resource_subsidies_faz_rare value = 0.1 }" + Lf + T(2) + "}" + Lf + T(1) + "}" + Lf + T(1) + "overlord_weight = { base = 100 }")),
            Text(output, VassalFixture.PresetsFile));
        Assert.Null(output.Get(VassalFixture.AiPresetsFile));
        Assert.EndsWith(MarketFixture.LfText("""
             preset_faz_outpost:0 "Outpost"
             preset_faz_outpost_desc:0 ""
             preset_faz_outpost_flavor_desc:0 ""
             resource_subsidies_faz_rare:0 "Rare"
            """) + Lf, Utf8WithBom(output, AddonBuilder.VassalLocalisationPath));
    }

    [Fact]
    public void Changed_defaults_of_built_in_types_replace_insert_or_remove_their_resource_terms()
    {
        var output = Build(new VassalTermsSettings(BaseTypeEdits:
        [
            new("preset_tributary", [new(Basic, 0.15, 0.75, 0.45)]),
            new("preset_guard", [new(Basic, -0.75, 0, 0)]),
            new("preset_vassal", [new(Basic, -0.3, 0.6, 0.1)]),
        ]));

        string T(int n) => string.Concat(Enumerable.Repeat(Tab, n));
        Assert.Equal(Replaced(Presets,
                ("{ key = resource_subsidies_basic value = 0.3 }", "{ key = resource_subsidies_basic value = 0.45 }"),
                (T(2) + "resource_terms = {" + Lf + T(3) + "{ key = resource_subsidies_basic value = -0.3 }" + Lf + T(2) + "}" + Lf, ""),
                (T(2) + "}" + Lf + T(1) + "}" + Lf + T(1) + "overlord_weight = { base = 100 }",
                    T(2) + "}" + Lf + T(2) + "resource_terms = {" + Lf + T(3) + "{ key = resource_subsidies_basic value = 0.1 }" + Lf + T(2) + "}" + Lf
                    + T(1) + "}" + Lf + T(1) + "overlord_weight = { base = 100 }")),
            Text(output, VassalFixture.PresetsFile));
        Assert.Null(output.Get(AddonBuilder.VassalPresetsPath));
        Assert.Null(output.Get(AddonBuilder.VassalGroupsPath));
        Assert.Null(output.Get(AddonBuilder.VassalLocalisationPath));
    }

    [Fact]
    public void A_type_change_that_keeps_the_games_defaults_leaves_the_presets_file_alone()
    {
        var output = Build(new VassalTermsSettings(BaseTypeEdits: [new("preset_tributary", [new(Basic, 0.15, 0.75, 0.3)])]));

        Assert.Equal(["README.txt", VassalFixture.ValuesFile, "descriptor.mod"], output.Files.Select(f => f.Path));
        Assert.Contains(Line("0.15", "preset_tributary"), Text(output, VassalFixture.ValuesFile));
    }

    [Fact]
    public void Group_changes_equal_to_the_game_change_nothing()
    {
        var output = Build(new VassalTermsSettings(BaseGroupEdits:
            [new(Basic, ["energy", "minerals", "food"], 0.5), new(Strategic, Weight: 1.5), new(Advanced)]));

        Assert.False(output.HasChanges);
        Assert.Equal(["README.txt", "descriptor.mod"], output.Files.Select(f => f.Path));
    }

    [Fact]
    public void Resources_on_one_line_are_replaced_on_that_line_and_an_emptied_group_keeps_its_braces()
    {
        var output = Build(new VassalTermsSettings(BaseGroupEdits: [new(Advanced, ["consumer_goods", "alloys"]), new(Strategic, [])]));

        Assert.Equal(Replaced(Values,
                ("resources = { alloys consumer_goods }", "resources = { consumer_goods alloys }"),
                ("resources = { volatile_motes exotic_gases rare_crystals }", "resources = { }")),
            Text(output, VassalFixture.ValuesFile));
    }

    [Fact]
    public void Shown_for_keeps_built_in_types_and_types_that_are_built_and_hides_a_group_none_of_them_remain_for()
    {
        var broken = Mining with { Key = "preset_faz_broken", Name = "" };
        var shown = Build(new VassalTermsSettings(Types: [broken, Mining],
            Groups: [RareGroup with { ShownFor = ["preset_faz_broken", "preset_guard", Mining.Key] }]));
        var hidden = Build(new VassalTermsSettings(Types: [broken], Groups: [RareGroup with { ShownFor = ["preset_faz_broken"] }]));

        Assert.Contains(Lf + Tab + "potential = {" + Lf + Tab + Tab + "OR = { agreement_preset = preset_guard agreement_preset = preset_faz_mining_concession }"
            + Lf + Tab + "}" + Lf, Text(shown, AddonBuilder.VassalGroupsPath));
        Assert.Contains(Lf + Tab + "potential = { always = no }" + Lf, Text(hidden, AddonBuilder.VassalGroupsPath));
        Assert.DoesNotContain("potential", Text(Build(new VassalTermsSettings(Groups: [RareGroup with { ShownFor = [] }])), AddonBuilder.VassalGroupsPath));
    }

    [Fact]
    public void Items_with_errors_are_left_out_and_the_rest_are_built()
    {
        var output = Build(new VassalTermsSettings(
            Types: [Mining with { Key = "preset_faz_broken", Name = "Broken", Icon = "nope" }, Mining],
            BaseTypeEdits: [new("preset_nope", [new(Basic, 0, 0.3)])],
            Groups: [RareGroup with { Key = "resource_subsidies_faz_broken", Resources = ["unknown"] }, RareGroup],
            BaseGroupEdits: [new("resource_subsidies_nope", ["energy"]), new(Advanced, ["consumer_goods", "volatile_motes"])]));

        Assert.Equal(MiningText, Text(output, AddonBuilder.VassalPresetsPath));
        Assert.Equal(RareText, Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Equal(ExampleValues, Text(output, VassalFixture.ValuesFile));
        Assert.Equal(ExampleLocalisation, Utf8WithBom(output, AddonBuilder.VassalLocalisationPath));
        Assert.Null(output.Get(VassalFixture.PresetsFile));
    }

    [Fact]
    public void Vassal_terms_off_or_only_items_with_errors_give_only_the_descriptor_and_an_empty_readme()
    {
        VassalTermsSettings[] cases =
        [
            new(),
            Example() with { Enabled = false },
            new(Types: [Mining with { Icon = "nope" }]),
            new(BaseGroupEdits: [new("resource_subsidies_nope", Weight: 2)]),
        ];

        foreach (var vassal in cases)
        {
            var output = Build(vassal);

            Assert.False(output.HasChanges);
            Assert.Equal(["README.txt", "descriptor.mod"], output.Files.Select(f => f.Path));
            Assert.Empty(output.Get("README.txt")!);
        }
        var addonsOff = AddonBuilder.Build(new AddonCatalogs(MarketCatalog.Empty, TechAddonCatalog.Empty, Files), new AddonSettings(VassalTerms: Example()), null);
        Assert.False(addonsOff.HasChanges);
    }

    [Fact]
    public void Builds_are_deterministic_and_the_same_with_or_without_names()
    {
        var settings = Everything();
        var reordered = settings with
        {
            Types = settings.Types!.Select(t => t with { Terms = t.Terms?.Reverse().ToDictionary(kv => kv.Key, kv => kv.Value) }).ToList(),
            Groups = settings.Groups!.ToList(),
        };

        var a = Build(settings);
        var b = Build(reordered, Named);

        Assert.Equal(7, a.Files.Count); // README, descriptor, the edited values and presets files, the two new files and the localisation
        Assert.Equal(a.Files.Select(f => f.Path), b.Files.Select(f => f.Path));
        for (var i = 0; i < a.Files.Count; i++) Assert.Equal(a.Files[i].Bytes, b.Files[i].Bytes);
    }

    [Fact]
    public void Edited_files_keep_their_bom_and_crlf_line_endings()
    {
        const string ModFile = "common/agreement_term_values/50_mod_groups.txt";
        string Crlfs(params string[] lines) => string.Join(Crlf, lines) + Crlf;
        var before = Crlfs("resource_subsidies_mod = {", Tab + "term = resource_subsidies", Tab + "resources = { }",
            Tab + "resource_min = {", Tab + Tab + "base = 0", Tab + "}", Tab + "resource_max = {", Tab + Tab + "base = 0", Tab + "}", "}");
        var after = Crlfs("resource_subsidies_mod = {", Tab + "term = resource_subsidies", Tab + "resources = { }",
            Tab + "resource_min = {", Tab + Tab + "base = 0", Tab + Tab + "modifier = { set = 0 agreement_preset = preset_faz_mining_concession } # Faz Addons", Tab + "}",
            Tab + "resource_max = {", Tab + Tab + "base = 0", Tab + Tab + "modifier = { set = 0 agreement_preset = preset_faz_mining_concession } # Faz Addons", Tab + "}", "}");
        byte[] Bom(string text) => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)];
        using var f = Game().Bytes("Some mod", ModFile, Bom(before));

        var output = Build(Example(), f.VassalCatalog());

        Assert.Equal(Bom(after), output.Get(ModFile));
    }

    [Fact]
    public void Localisation_cleans_line_breaks_and_quotes()
    {
        var output = Build(new VassalTermsSettings(Types: [Mining with { Name = "The " + Q + "Mines" + Q, Description = "One" + Crlf + "two" + Lf + "three" }],
            Groups: [RareGroup with { Name = "Rare" + (char)13 + "ish" }]));

        Assert.Equal("l_english:" + Lf
            + " preset_faz_mining_concession:0 " + Q + "The 'Mines'" + Q + Lf
            + " preset_faz_mining_concession_desc:0 " + Q + "One two three" + Q + Lf
            + " preset_faz_mining_concession_flavor_desc:0 " + Q + "Ore flows upward; protection flows down." + Q + Lf
            + " resource_subsidies_faz_rare:0 " + Q + "Rare ish" + Q + Lf,
            Utf8WithBom(output, AddonBuilder.VassalLocalisationPath));
    }

    [Fact]
    public void Numbers_are_invariant_with_up_to_4_decimals()
    {
        var output = Build(new VassalTermsSettings(Types: [Mining with { Contribution = [new(Basic, 0.1 + 0.05, 0.6000000001, 0.3)] }],
            Groups: [RareGroup with { Weight = 1.23456 }]));

        Assert.Contains(Line("0.15", Mining.Key), Text(output, VassalFixture.ValuesFile));
        Assert.Contains(Lf + Tab + "subsidy_multiplier = 1.2346" + Lf, Text(output, AddonBuilder.VassalGroupsPath));
    }

    [Fact]
    public void VassalText_is_one_custom_types_or_groups_block()
    {
        Assert.Equal(MiningText, AddonBuilder.VassalText(Mining, Files));
        Assert.Equal(RareText, AddonBuilder.VassalText(RareGroup, Example(), Files, TechAddonCatalog.Empty));
        Assert.Contains("icon = " + Q + Q, AddonBuilder.VassalText(Mining with { Icon = "" }, Files)); // written even with errors
    }

    [Fact]
    public void VassalText_of_a_built_in_group_previews_the_lines_added_to_it()
    {
        Assert.Equal(MarketFixture.LfText("""
            resource_subsidies_basic = {
            	…
            	resources = { energy minerals }
            	resource_min = {
            		…
            		modifier = { set = -0.3 agreement_preset = preset_vassal } # Faz Addons
            		modifier = { set = 0.15 agreement_preset = preset_tributary } # Faz Addons
            		modifier = { set = 0.15 agreement_preset = preset_faz_mining_concession } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_outpost } # Faz Addons
            	}
            	resource_max = {
            		…
            		modifier = { set = 0.6 agreement_preset = preset_vassal } # Faz Addons
            		modifier = { set = 0.75 agreement_preset = preset_tributary } # Faz Addons
            		modifier = { set = 0.6 agreement_preset = preset_faz_mining_concession } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_outpost } # Faz Addons
            	}
            }
            """) + Lf, AddonBuilder.VassalText(Files.FindGroup(Basic)!, Everything(), Files, TechAddonCatalog.Empty));
        Assert.StartsWith(MarketFixture.LfText("""
            resource_subsidies_strategic = {
            	…
            	subsidy_multiplier = 1.25
            	resource_min = {
            """), AddonBuilder.VassalText(Files.FindGroup(Strategic)!, Everything(), Files, TechAddonCatalog.Empty));
        Assert.Equal("resource_subsidies_basic = {" + Lf + Tab + "…" + Lf + "}" + Lf, AddonBuilder.VassalText(Files.FindGroup(Basic)!, new VassalTermsSettings(), Files, TechAddonCatalog.Empty));
    }

    // ---- The settings

    [Fact]
    public void Active_addons_include_vassal_terms_when_it_is_on_with_anything_to_build()
    {
        var vassal = new VassalTermsSettings(Groups: [RareGroup]);

        Assert.Equal(["Vassal Terms"], new AddonSettings(true, VassalTerms: vassal).ActiveAddons);
        Assert.Equal(["Marketplace", "Vassal Terms"], new AddonSettings(true, new MarketplaceSettings(MaxBaseAmounts: 500), VassalTerms: vassal).ActiveAddons);
        foreach (var only in new VassalTermsSettings[] { new(Types: [Mining]), new(BaseTypeEdits: [new("preset_vassal", [])]), new(BaseGroupEdits: [new(Basic)]) })
            Assert.True(new AddonSettings(true, VassalTerms: only).MayChangeGame);
        Assert.Empty(new AddonSettings(true, VassalTerms: vassal with { Enabled = false }).ActiveAddons);
        Assert.Empty(new AddonSettings(true, VassalTerms: new VassalTermsSettings()).ActiveAddons);
        Assert.Empty(new AddonSettings(false, VassalTerms: vassal).ActiveAddons);
    }
}
