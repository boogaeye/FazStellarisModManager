using System.Text;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>
/// Faz Addons' lines for the term values custom subject types block and for the full diplomatic weight switch, added to the game's term values
/// files in place; the tooltip text of blocked values; named perks; and the preview of those lines.
/// </summary>
public class AddonBuilderVassalBlockedTests
{
    static readonly string Lf = MarketFixture.Lf;
    static readonly string Tab = ((char)9).ToString();

    const string Strategic = AddonBuilderVassalTests.Strategic;
    const string MoreValuesFile = AddonBuilderVassalTests.MoreValuesFile;
    const string OtherValuesFile = "common/agreement_term_values/02_other_values.txt";

    // A value in the layout of the game's joins_subject_wars_none (a possible with custom tooltips, one about a civic) and the game's
    // naval_cap_unmodified, added to the fixture's term values file, which also holds the built-in groups.
    const string GameShapes = """
        joins_subject_wars_none = {
        	term = joins_subject_wars
        	loyalty_change = -10
        	activate_effect = {
        		set_rule_join_subject_wars = none
        	}

        	possible = {
        		custom_tooltip = {
        			fail_text = not_allowed_for_scholarium
        			NOT = {
        				agreement_preset = preset_scholarium
        			}
        		}
        		custom_tooltip = {
        			fail_text = not_allowed_for_feudal_society
        			NOT = {
        				owner = { has_civic = civic_feudal_realm }
        			}
        		}
        	}
        }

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

        	extra_term_text_subject = loyalty_effects_subject

        }
        """;

    // A file holding a value no type blocks.
    const string OtherValues = "subject_ideological_control = { term = subject_ideology }";

    static readonly string Values = MarketFixture.LfText(VassalFixture.Values) + Lf + Lf + MarketFixture.LfText(GameShapes) + Lf;
    static readonly string MoreValues = MarketFixture.LfText(AddonBuilderVassalTests.MoreValues);

    // The synthetic game with specialists, the base game's terms (and its hidden naval capacity term), the example's values and icons, and the
    // values above.
    static MarketFixture Game() => VassalFixture.GameWithSpecialists()
        .Base(VassalFixture.TermsFile, MarketFixture.LfText(AddonBuilderVassalTests.Terms))
        .Base("common/agreement_terms/01_naval.txt", "naval_capacity = { term_type = discrete hidden = yes }")
        .Base(VassalFixture.ValuesFile, Values)
        .Base(MoreValuesFile, MoreValues)
        .Base(OtherValuesFile, OtherValues)
        .Base("interface/more_diplomacy.gfx", MarketFixture.LfText(AddonBuilderVassalTests.MoreSprites));

    // The game as Apply reads it (files only) and as the Addons tab does (with names).
    static readonly VassalCatalog Files = Read(names: false);
    static readonly VassalCatalog Named = Read(names: true);

    static VassalCatalog Read(bool names, Func<MarketFixture, MarketFixture>? mods = null)
    {
        using var f = (mods ?? (x => x))(Game());
        return f.VassalCatalog(names ? VassalFixture.Names() : null);
    }

    static AddonOutput Build(VassalTermsSettings vassal, VassalCatalog? catalog = null) =>
        AddonBuilder.Build(new AddonCatalogs(MarketCatalog.Empty, TechAddonCatalog.Empty, catalog ?? Files),
            new AddonSettings(Enabled: true, VassalTerms: vassal), "Cepheus v4.6.1");

    static string Text(AddonOutput output, string path) => Encoding.UTF8.GetString(output.Get(path)!);

    static string Utf8WithBom(AddonOutput output, string path) => Encoding.UTF8.GetString(output.Get(path)![3..]);

    static string T(int n) => string.Concat(Enumerable.Repeat(Tab, n));

    static int Count(string text, string part) => (text.Length - text.Replace(part, "").Length) / part.Length;

    static string Replaced(string text, params (string From, string To)[] edits) =>
        edits.Aggregate(text, (t, e) =>
        {
            Assert.Equal(1, Count(t, e.From));
            return t.Replace(e.From, e.To);
        });

    // The line a blocked value gets for a type, and the one naval_cap_unmodified gets for a type with the switch.
    static string Tooltip(string slug) =>
        "custom_tooltip = { fail_text = faz_not_allowed_" + slug + " NOT = { agreement_preset = preset_faz_" + slug + " } } # Faz Addons";

    static string Weight(string slug) => "NOT = { agreement_preset = preset_faz_" + slug + " } # Faz Addons";

    // The mockup's Mining Concession blocking a value with a possible in the game's layout, one without (on one line) and one in a file without
    // groups, plus a value it can't block and one twice, and keeping its full diplomatic weight.
    static readonly SubjectType Mining = AddonBuilderVassalTests.Mining with
    {
        Blocked = ["joins_subject_wars_none", "subject_can_be_integrated", "made_up_value", "subject_can_expand", "JOINS_SUBJECT_WARS_NONE"],
        FullDiplomaticWeight = true,
    };

    // A second type blocking one of the same values.
    static readonly SubjectType Outpost = new("preset_faz_outpost", "Outpost", "", "", "GFX_diplomacy_status_is_vassal", "preset_vassal",
        Contribution: [new(Strategic, -0.75, 0.75)], Blocked: ["joins_subject_wars_none"]);

    static VassalTermsSettings Settings(params SubjectType[] types) => new(Types: types, Groups: [AddonBuilderVassalTests.RareGroup]);

    static SubjectType Unblocked(SubjectType t) => t with { Blocked = null, FullDiplomaticWeight = false };

    [Fact]
    public void Blocked_values_and_the_switch_add_their_lines_to_the_games_term_values_files_and_every_other_byte_stays_the_same()
    {
        var output = Build(Settings(Mining, Outpost));
        var plain = Build(Settings(Unblocked(Mining), Unblocked(Outpost)));

        // The groups' lines stay as they are; the file is written once with them and the new lines.
        Assert.Single(output.Files, f => f.Path == VassalFixture.ValuesFile);
        Assert.Equal(Replaced(Text(plain, VassalFixture.ValuesFile),
                // At the end of the possible, after the game's tooltips: a line per type, in settings order.
                (T(4) + "owner = { has_civic = civic_feudal_realm }" + Lf + T(3) + "}" + Lf + T(2) + "}" + Lf,
                    T(4) + "owner = { has_civic = civic_feudal_realm }" + Lf + T(3) + "}" + Lf + T(2) + "}" + Lf
                    + T(2) + Tooltip("mining_concession") + Lf + T(2) + Tooltip("outpost") + Lf),
                // A value without a possible gets one.
                ("subject_can_expand = { term = subject_expand }",
                    "subject_can_expand = { term = subject_expand" + Lf + T(1) + "possible = { # Faz Addons" + Lf + T(2) + Tooltip("mining_concession") + Lf
                    + T(1) + "} # Faz Addons" + Lf + "}"),
                // Only the type with the switch is excluded from the game's diplomatic weight value.
                (T(3) + "agreement_preset = preset_doctrinal_proxy" + Lf + T(2) + "}" + Lf,
                    T(3) + "agreement_preset = preset_doctrinal_proxy" + Lf + T(2) + "}" + Lf + T(2) + Weight("mining_concession") + Lf)),
            Text(output, VassalFixture.ValuesFile));

        // A file without groups is shipped for its blocked value alone; one without blocked values isn't.
        Assert.Null(plain.Get(MoreValuesFile));
        Assert.Equal(Replaced(MoreValues,
                ("subject_can_be_integrated = { term = subject_integration }",
                    "subject_can_be_integrated = { term = subject_integration" + Lf + T(1) + "possible = { # Faz Addons" + Lf + T(2) + Tooltip("mining_concession") + Lf
                    + T(1) + "} # Faz Addons" + Lf + "}")),
            Text(output, MoreValuesFile));
        Assert.Null(output.Get(OtherValuesFile));

        // The other files are the same.
        foreach (var (path, bytes) in plain.Files.Where(f => f.Path != VassalFixture.ValuesFile && f.Path != AddonBuilder.VassalLocalisationPath))
            Assert.Equal(bytes, output.Get(path));
    }

    [Fact]
    public void Two_types_blocking_one_value_get_a_line_each_in_settings_order_and_the_order_of_blocked_values_changes_nothing()
    {
        var a = Build(Settings(Mining, Outpost));
        var reversed = Build(Settings(Mining with { Blocked = [.. Mining.Blocked!.Reverse()] }, Outpost));
        var swapped = Build(Settings(Outpost, Mining));

        Assert.Equal(a.Files.Select(f => f.Path), reversed.Files.Select(f => f.Path));
        for (var i = 0; i < a.Files.Count; i++) Assert.Equal(a.Files[i].Bytes, reversed.Files[i].Bytes);
        // Listed twice (in another case), the value still gets one line: two for Mining Concession in the file, the other in subject_can_expand.
        Assert.Equal(2, Count(Text(a, VassalFixture.ValuesFile), Tooltip("mining_concession")));
        Assert.Contains(T(2) + Tooltip("outpost") + Lf + T(2) + Tooltip("mining_concession") + Lf + T(1) + "}", Text(swapped, VassalFixture.ValuesFile));
    }

    [Fact]
    public void Each_type_with_the_switch_gets_a_line_in_settings_order()
    {
        var output = Build(Settings(Mining, Outpost with { FullDiplomaticWeight = true }));

        Assert.Contains(T(3) + "agreement_preset = preset_doctrinal_proxy" + Lf + T(2) + "}" + Lf
            + T(2) + Weight("mining_concession") + Lf + T(2) + Weight("outpost") + Lf + T(1) + "}" + Lf, Text(output, VassalFixture.ValuesFile));
    }

    [Fact]
    public void Only_definitions_with_the_values_term_get_lines_and_a_file_is_shipped_for_them_alone()
    {
        const string ModFile = "common/agreement_term_values/50_mod_values.txt";
        var before = MarketFixture.LfText("""
            subject_can_expand = { term = subject_diplomacy }
            subject_can_expand = {
            	term = subject_expand
            	possible = { always = yes }
            }
            naval_cap_unmodified = { term = something_else }
            naval_cap_unmodified = {
            	term = naval_capacity
            }
            """);
        var catalog = Read(names: false, f => f.Mod("Some mod", ModFile, before));

        var output = Build(Settings(Mining), catalog);

        Assert.Equal(MarketFixture.LfText("""
            subject_can_expand = { term = subject_diplomacy }
            subject_can_expand = {
            	term = subject_expand
            	possible = { always = yes
            		custom_tooltip = { fail_text = faz_not_allowed_mining_concession NOT = { agreement_preset = preset_faz_mining_concession } } # Faz Addons
            	}
            }
            naval_cap_unmodified = { term = something_else }
            naval_cap_unmodified = {
            	term = naval_capacity
            	possible = { # Faz Addons
            		NOT = { agreement_preset = preset_faz_mining_concession } # Faz Addons
            	} # Faz Addons
            }
            """), Text(output, ModFile));
        // The game's file still gets its lines too.
        Assert.Contains(Weight("mining_concession"), Text(output, VassalFixture.ValuesFile));
    }

    [Fact]
    public void Each_type_with_a_value_it_blocks_gets_the_games_not_allowed_text()
    {
        var onlyUnblockable = new SubjectType("preset_faz_plain", "Plain", "", "", "GFX_diplomacy_status_is_vassal", "preset_vassal",
            Contribution: [new(Strategic, -0.75, 0.75)], Blocked: ["made_up_value"]);

        var output = Build(Settings(Mining, onlyUnblockable, Outpost));

        var loc = Utf8WithBom(output, AddonBuilder.VassalLocalisationPath);
        Assert.EndsWith(MarketFixture.LfText("""
             faz_not_allowed_mining_concession:0 "$TRIGGER_FAIL$Not allowed for §YMining Concession§! preset."
             faz_not_allowed_outpost:0 "$TRIGGER_FAIL$Not allowed for §YOutpost§! preset."
            """) + Lf, loc);
        Assert.DoesNotContain("faz_not_allowed_plain", loc);
        Assert.DoesNotContain("faz_not_allowed", Utf8WithBom(Build(Settings(Unblocked(Mining))), AddonBuilder.VassalLocalisationPath));
    }

    [Fact]
    public void A_type_left_out_because_it_blocks_its_own_starting_value_writes_no_possible_lines_and_no_not_allowed_text()
    {
        // Mining starts at joins_overlord_wars_none, so blocking it is an error and the whole type is left out (with the switch and another block too).
        var left = Mining with { Blocked = ["joins_overlord_wars_none", "joins_subject_wars_none"] };
        Assert.DoesNotContain(VassalValidator.Buildable(Settings(left), Files, TechAddonCatalog.Empty).Types, t => ReferenceEquals(t, left));

        var output = Build(Settings(left));

        foreach (var file in output.Files)
        {
            var text = Encoding.UTF8.GetString(file.Bytes);
            Assert.DoesNotContain("preset_faz_mining_concession", text);
            Assert.DoesNotContain("faz_not_allowed_", text);
            Assert.DoesNotContain("# Faz Addons", text);
        }
    }

    // A specialist with bonuses at both levels: level I's subject perk is named (with spaces around), level II's overlord perk too, and level I
    // has an overlord perk name but no overlord bonuses, so no such perk.
    static readonly SubjectType Ward = new("preset_faz_ward", "Ward", "", "", "GFX_diplomacy_status_is_vassal", "preset_vassal",
        Contribution: [new(Strategic, -0.3, 0.3)],
        Levels: new SubjectLevels("bulwark", Steps:
        [
            new(Subject: [new("ship_speed_mult", 0.1)], SubjectPerk: "  Shield Bearers ", OverlordPerk: "Unused"),
            new(10, [new("ship_speed_mult", 0.2)], [new("country_unity_produces_mult", 0.05)], OverlordPerk: "Shield Lords"),
        ]));

    [Fact]
    public void Named_perks_replace_the_generated_names()
    {
        var loc = Utf8WithBom(Build(Settings(Ward)), AddonBuilder.VassalLocalisationPath);

        Assert.Contains(MarketFixture.LfText("""
             faz_ward_1_subject:0 "Shield Bearers"
             faz_ward_2_subject:0 "Ward Bonuses II"
             faz_ward_2_overlord:0 "Shield Lords"
            """) + Lf, loc);
        Assert.DoesNotContain("faz_ward_1_overlord", loc);
        Assert.DoesNotContain("Unused", loc);
    }

    [Fact]
    public void Builds_are_deterministic_and_the_same_with_or_without_names()
    {
        var settings = Settings(Mining, Outpost with { FullDiplomaticWeight = true }, Ward);
        var reordered = settings with
        {
            Types = settings.Types!.Select(t => t with { Terms = t.Terms?.Reverse().ToDictionary(kv => kv.Key, kv => kv.Value) }).ToList(),
        };

        var a = Build(settings);
        var b = Build(reordered, Named);
        var again = Build(settings);

        Assert.Equal(a.Files.Select(f => f.Path), b.Files.Select(f => f.Path));
        Assert.Contains(a.Files, f => f.Path == MoreValuesFile);
        for (var i = 0; i < a.Files.Count; i++)
        {
            Assert.Equal(a.Files[i].Bytes, b.Files[i].Bytes);
            Assert.Equal(a.Files[i].Bytes, again.Files[i].Bytes);
        }
    }

    [Fact]
    public void VassalText_previews_the_lines_a_type_adds_to_the_games_term_values()
    {
        // In blocked order, without values it can't block or listed twice, then the switch's.
        Assert.Equal("joins_subject_wars_none: " + Tooltip("mining_concession") + Lf
            + "subject_can_be_integrated: " + Tooltip("mining_concession") + Lf
            + "subject_can_expand: " + Tooltip("mining_concession") + Lf
            + "naval_cap_unmodified: " + Weight("mining_concession") + Lf,
            AddonBuilder.VassalText(Mining, Files, TechAddonCatalog.Empty).GameLines);
        // Keys as the game writes them.
        Assert.Equal("subject_can_expand: " + Tooltip("outpost") + Lf,
            AddonBuilder.VassalText(Outpost with { Blocked = ["Subject_Can_Expand"] }, Files, TechAddonCatalog.Empty).GameLines);
        Assert.Equal("naval_cap_unmodified: " + Weight("outpost") + Lf,
            AddonBuilder.VassalText(Outpost with { Blocked = ["made_up_value"], FullDiplomaticWeight = true }, Files, TechAddonCatalog.Empty).GameLines);
        Assert.Equal("", AddonBuilder.VassalText(AddonBuilderVassalTests.Mining, Files, TechAddonCatalog.Empty).GameLines);
        // Written even with errors (a blocked starting value).
        Assert.Contains("subject_can_expand_with_tithe: ",
            AddonBuilder.VassalText(Mining with { Blocked = ["subject_can_expand_with_tithe"] }, Files, TechAddonCatalog.Empty).GameLines);
    }
}
