using System.Text;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>
/// Faz Addons' files for subject type bonuses (a hidden agreement term) and levels (a specialist type with perks, level-up messages and a range
/// line per level), and for the per-level ranges of changes to the game's specialists.
/// </summary>
public class AddonBuilderVassalLevelsTests
{
    static readonly string Lf = MarketFixture.Lf;

    const string Basic = AddonBuilderVassalTests.Basic;
    const string Strategic = AddonBuilderVassalTests.Strategic;
    const string Rare = AddonBuilderVassalTests.Rare;
    const string Tiers = "resource_subsidies_tiers";
    const string OrTiers = "resource_subsidies_or_tiers";

    // The large Prospectorium sprite (the specialist fixture lacks it), and the variants of the two ethics the example likes and dislikes.
    const string MoreSprites = """
        spriteTypes = {
        	spriteType = { name = "GFX_diplomacy_specialist_subject_prospectorium_large" texturefile = "gfx/pl.dds" }
        }
        """;

    const string MoreEthics = """
        ethic_absolute_materialist = { }
        ethic_fanatic_spiritualist = { }
        """;

    // The synthetic game with specialists (Bulwark with per-tier ranges in 10_specialists.txt), the base game's terms and the example's values,
    // icons and ethics. The term values files the build edits in place keep their line endings, so they are given with LF whatever the
    // checkout's.
    static MarketFixture Game() => VassalFixture.GameWithSpecialists()
        .Base(VassalFixture.ValuesFile, MarketFixture.LfText(VassalFixture.Values))
        .Base(VassalFixture.SpecialistValuesFile, MarketFixture.LfText(VassalFixture.SpecialistValues))
        .Base(VassalFixture.TermsFile, MarketFixture.LfText(AddonBuilderVassalTests.Terms))
        .Base(AddonBuilderVassalTests.MoreValuesFile, MarketFixture.LfText(AddonBuilderVassalTests.MoreValues))
        .Base("interface/more_diplomacy.gfx", MarketFixture.LfText(AddonBuilderVassalTests.MoreSprites))
        .Base("interface/more_specialists.gfx", MarketFixture.LfText(MoreSprites))
        .Base("common/ethics/01_more_ethics.txt", MarketFixture.LfText(MoreEthics));

    // The game as Apply reads it (files only), and as the Addons tab does (names, and this PC's modifiers.log).
    static readonly VassalCatalog Files = Read(names: false);
    static readonly VassalCatalog Named = Read(names: true);
    static readonly TechAddonCatalog Techs = ReadTechs(full: false);
    static readonly TechAddonCatalog NamedTechs = ReadTechs(full: true);

    static VassalCatalog Read(bool names)
    {
        using var f = Game();
        return f.VassalCatalog(names ? VassalFixture.Names() : null);
    }

    static TechAddonCatalog ReadTechs(bool full)
    {
        using var f = Game();
        return full ? f.TechCatalog(VassalFixture.Names(), MarketFixture.LfText(VassalFixture.ModifiersLog)) : f.TechCatalog();
    }

    static AddonOutput Build(VassalTermsSettings vassal, VassalCatalog? catalog = null, TechAddonCatalog? techs = null) =>
        AddonBuilder.Build(new AddonCatalogs(MarketCatalog.Empty, techs ?? Techs, catalog ?? Files),
            new AddonSettings(Enabled: true, VassalTerms: vassal), "Cepheus v4.6.1");

    static string Text(AddonOutput output, string path) => Encoding.UTF8.GetString(output.Get(path)!);

    static string Utf8WithBom(AddonOutput output, string path)
    {
        var bytes = output.Get(path)!;
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        return Encoding.UTF8.GetString(bytes[3..]);
    }

    static int Count(string text, string part) => (text.Length - text.Replace(part, "").Length) / part.Length;

    // ---- The mockup's Mining Concession: bonuses for both sides, and three Prospectorium levels liked by Materialists and disliked by
    // Spiritualists, each with its own bonuses, and per-level ranges in two built-in groups and the custom Rare group.

    static readonly SubjectType Concession = AddonBuilderVassalTests.Mining with
    {
        SubjectBonuses = [new("country_minerals_produces_mult", 0.1), new("diplo_weight_mult", -0.25)],
        OverlordBonuses = [new("country_minerals_produces_mult", 0.03), new("starbase_upgrade_cost_mult", -0.1, Once: true)],
        Levels = new SubjectLevels("prospectorium", "ethic_materialist", "ethic_spiritualist",
        [
            new(Subject: [new("country_minerals_produces_mult", 0.1), new("country_energy_produces_mult", -0.1)],
                Overlord: [new("country_minerals_produces_mult", 0.02)]),
            new(10, [new("country_minerals_produces_mult", 0.2), new("country_energy_produces_mult", -0.15)],
                [new("country_minerals_produces_mult", 0.04)],
                [new(Basic, 0.3, 0.75), new(Strategic, 0.3, 0.75), new(Rare, 0, 0.6)]),
            new(30, [new("country_minerals_produces_mult", 0.3), new("country_energy_produces_mult", -0.2), new("country_alloys_produces_mult", 0.05)],
                [new("country_minerals_produces_mult", 0.06)],
                [new(Basic, 0.45, 0.75), new(Rare, 0.25, 0.75)]),
        ]),
    };

    static readonly ResourceGroup RareGroup = AddonBuilderVassalTests.RareGroup;

    static readonly string ConcessionPresetText = MarketFixture.LfText("""
        preset_faz_mining_concession = {
        	icon = "GFX_diplomacy_status_is_satrapy"
        	specialist_type = specialist_faz_mining_concession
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
        			{ key = specialist_type value = specialist_faz_mining_concession }
        			{ key = subject_loyalty value = subject_loyalty_effects }
        			{ key = protectorate value = subject_is_not_protectorate }
        			{ key = faz_subject_conditions value = faz_conditions_mining_concession }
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

    static readonly string RareLevelsText = MarketFixture.LfText("""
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
        		modifier = { set = 0 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 }
        		modifier = { set = 0.25 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 }
        	}
        	resource_max = {
        		base = 0
        		modifier = { set = 0.5 agreement_preset = preset_faz_mining_concession }
        		modifier = { set = 0.6 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 }
        		modifier = { set = 0.75 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 }
        	}
        }
        """) + Lf;

    static readonly string ConditionsText = MarketFixture.LfText("""
        faz_conditions_mining_concession = {
        	term = faz_subject_conditions
        	possible = { agreement_preset = preset_faz_mining_concession }
        	target_modifier = { country_minerals_produces_mult = 0.1 diplo_weight_mult = -0.25 }
        	owner_modifier = { country_minerals_produces_mult = 0.03 }
        	unique_owner_modifier = { starbase_upgrade_cost_mult = -0.1 }
        	extra_term_text_subject = faz_conditions_mining_concession_text
        	extra_term_text_overlord = faz_conditions_mining_concession_text
        }
        """) + Lf;

    static readonly string SpecialistValueText = MarketFixture.LfText("""
        specialist_faz_mining_concession = {
        	term = specialist_type
        	triggered_loyalty_change = { trigger = { target = { OR = { has_ethic = ethic_materialist has_ethic = ethic_fanatic_materialist has_ethic = ethic_absolute_materialist } } } loyalty_change = 5 ai_acceptance = { subject = 25 } }
        	triggered_loyalty_change = { trigger = { target = { OR = { has_ethic = ethic_spiritualist has_ethic = ethic_fanatic_spiritualist } } } loyalty_change = -20 ai_acceptance = { subject = -100 } }
        	activate_effect = { convert_to_specialist = specialist_faz_mining_concession }
        	potential = { agreement_preset = preset_faz_mining_concession }
        }
        """) + Lf;

    static readonly string SpecialistText = MarketFixture.LfText("""
        specialist_faz_mining_concession = {
        	icon = "GFX_diplomacy_specialist_subject_prospectorium"
        	icon_large = "GFX_diplomacy_specialist_subject_prospectorium_large"
        	preferred_ethic = ethic_materialist
        	base_conversion_time = 30
        	levels = {
        		{
        			experience_needed_for_next_level = 1200
        			perks = { faz_mining_concession_1_subject faz_mining_concession_1_overlord }
        		}
        		{
        			experience_needed_for_next_level = 3600
        			perks = { faz_mining_concession_2_subject faz_mining_concession_2_overlord }
        		}
        		{
        			perks = { faz_mining_concession_3_subject faz_mining_concession_3_overlord }
        		}
        	}
        }
        """) + Lf;

    static readonly string PerksText = MarketFixture.LfText("""
        faz_mining_concession_1_subject = { main_perk = yes subject_modifier = { country_minerals_produces_mult = 0.1 country_energy_produces_mult = -0.1 } }
        faz_mining_concession_1_overlord = { main_perk = yes overlord_modifier = { country_minerals_produces_mult = 0.02 } }
        faz_mining_concession_2_subject = { main_perk = yes subject_modifier = { country_minerals_produces_mult = 0.2 country_energy_produces_mult = -0.15 } }
        faz_mining_concession_2_overlord = { main_perk = yes overlord_modifier = { country_minerals_produces_mult = 0.04 } }
        faz_mining_concession_3_subject = { main_perk = yes subject_modifier = { country_minerals_produces_mult = 0.3 country_energy_produces_mult = -0.2 country_alloys_produces_mult = 0.05 } }
        faz_mining_concession_3_overlord = { main_perk = yes overlord_modifier = { country_minerals_produces_mult = 0.06 } }
        """) + Lf;

    static readonly string MessagesText = MarketFixture.LfText("""
        message_type = {
        	key = "SUBJECT_LEVEL_UP_specialist_faz_mining_concession"
        	icon = "GFX_message_prospectorium_level_up"
        	icon_frame = 1
        	sound = "discovery"
        	ping = "mixed_notification_green"
        	category = diplomacy
        }

        message_type = {
        	key = "WE_LEVEL_UP_specialist_faz_mining_concession"
        	icon = "GFX_message_prospectorium_level_up"
        	icon_frame = 1
        	sound = "discovery"
        	ping = "mixed_notification_green"
        	category = diplomacy
        }
        """) + Lf;

    // The level boxes of the specialist panel: the engine draws level N with GFX_specialist_tier_<specialist>_N_off/_on (main perks have no
    // icon of their own), so each level gets the game's images of the chosen icon.
    static readonly string TiersText = MarketFixture.LfText("""
        spriteTypes = {
        	spriteType = { name = "GFX_specialist_tier_specialist_faz_mining_concession_1_off" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_prospectorium_1_off.dds" }
        	spriteType = { name = "GFX_specialist_tier_specialist_faz_mining_concession_1_on" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_prospectorium_1_on.dds" }
        	spriteType = { name = "GFX_specialist_tier_specialist_faz_mining_concession_2_off" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_prospectorium_2_off.dds" }
        	spriteType = { name = "GFX_specialist_tier_specialist_faz_mining_concession_2_on" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_prospectorium_2_on.dds" }
        	spriteType = { name = "GFX_specialist_tier_specialist_faz_mining_concession_3_off" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_prospectorium_3_off.dds" }
        	spriteType = { name = "GFX_specialist_tier_specialist_faz_mining_concession_3_on" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_prospectorium_3_on.dds" }
        }
        """) + Lf;

    const string TermsText = "faz_subject_conditions = { term_type = discrete hidden = yes }";

    static readonly string ConcessionLocalisation = MarketFixture.LfText("""
        l_english:
         preset_faz_mining_concession:0 "Mining Concession"
         preset_faz_mining_concession_desc:0 "The subject keeps its sovereignty but its mines answer to the overlord."
         preset_faz_mining_concession_flavor_desc:0 "Ore flows upward; protection flows down."
         resource_subsidies_faz_rare:0 "Rare"
         faz_subject_conditions:0 "Conditions"
         faz_conditions_mining_concession:0 "Mining Concession Conditions"
         faz_conditions_mining_concession_text:0 "$MODIFIER$"
         specialist_faz_mining_concession:0 "Mining Concession"
         specialist_faz_mining_concession_desc:0 "The subject keeps its sovereignty but its mines answer to the overlord."
         specialist_faz_mining_concession_subject_modifier:0 "Mining Concession"
         specialist_faz_mining_concession_subject_modifier_desc:0 ""
         specialist_faz_mining_concession_overlord_modifier:0 "Mining Concession Advisory"
         specialist_faz_mining_concession_overlord_modifier_desc:0 ""
         faz_mining_concession_1_subject:0 "Mining Concession Bonuses I"
         faz_mining_concession_1_overlord:0 "Mining Concession Advisory I"
         faz_mining_concession_2_subject:0 "Mining Concession Bonuses II"
         faz_mining_concession_2_overlord:0 "Mining Concession Advisory II"
         faz_mining_concession_3_subject:0 "Mining Concession Bonuses III"
         faz_mining_concession_3_overlord:0 "Mining Concession Advisory III"
         MESSAGE_SUBJECT_LEVEL_UP_specialist_faz_mining_concession_TITLE:0 "Mining Concession Specialist Subject Leveled Up"
         MESSAGE_WE_LEVEL_UP_specialist_faz_mining_concession_TITLE:0 "Mining Concession $MESSAGE_WE_LEVEL_UP_TITLE$"
        """) + Lf;

    // The game's term values file with the example's ranges appended: level I's line, then one per later level with its effective range (equal
    // ones too); Unity, which level I doesn't allow, keeps its single 0 to 0 line.
    static readonly string ConcessionValues = MarketFixture.LfText("""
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
        		modifier = { set = 0.3 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 } # Faz Addons
        		modifier = { set = 0.45 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 } # Faz Addons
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
        		modifier = { set = 0.75 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 } # Faz Addons
        		modifier = { set = 0.75 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 } # Faz Addons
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
        		modifier = { set = 0 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 } # Faz Addons
        		modifier = { set = 0 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 } # Faz Addons
        	}
        	resource_max = {
        		modifier = { set = 0.6 has_country_flag = rich }
        		modifier = { set = 0.3 agreement_preset = preset_faz_mining_concession } # Faz Addons
        		modifier = { set = 0.3 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 } # Faz Addons
        		modifier = { set = 0.3 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 } # Faz Addons
        	}
        }

        resource_subsidies_strategic = {
        	term = resource_subsidies
        	resources = { volatile_motes exotic_gases rare_crystals }
        	subsidy_multiplier = 1.5
        	resource_min = { base = @subsidy_minimum
        		modifier = { set = 0.15 agreement_preset = preset_faz_mining_concession } # Faz Addons
        		modifier = { set = 0.3 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 } # Faz Addons
        		modifier = { set = 0.3 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 } # Faz Addons
        	}
        	resource_max = { base = @subsidy_maximum
        		modifier = { set = 0.75 agreement_preset = preset_faz_mining_concession } # Faz Addons
        		modifier = { set = 0.75 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 2 } # Faz Addons
        		modifier = { set = 0.75 agreement_preset = preset_faz_mining_concession has_active_specialization = specialist_faz_mining_concession specialist_tier = 3 } # Faz Addons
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

    [Fact]
    public void The_mockups_mining_concession_gets_its_bonuses_term_its_specialist_with_perks_and_messages_and_a_range_line_per_level()
    {
        var output = Build(new VassalTermsSettings(Types: [Concession], Groups: [RareGroup]));

        Assert.Equal(["README.txt", AddonBuilder.VassalPresetsPath, VassalFixture.ValuesFile, VassalFixture.SpecialistValuesFile, AddonBuilder.VassalGroupsPath,
            AddonBuilder.VassalTermsPath, AddonBuilder.VassalMessagesPath, AddonBuilder.VassalPerksPath, AddonBuilder.VassalSpecialistsPath, "descriptor.mod",
            AddonBuilder.VassalTiersPath, AddonBuilder.VassalLocalisationPath], output.Files.Select(f => f.Path));
        Assert.Equal(TermsText + Lf, Text(output, AddonBuilder.VassalTermsPath));
        Assert.Equal(TiersText, Text(output, AddonBuilder.VassalTiersPath));
        Assert.Equal(ConcessionPresetText, Text(output, AddonBuilder.VassalPresetsPath));
        Assert.Equal(RareLevelsText + Lf + ConditionsText + Lf + SpecialistValueText, Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Equal(SpecialistText, Text(output, AddonBuilder.VassalSpecialistsPath));
        Assert.Equal(PerksText, Text(output, AddonBuilder.VassalPerksPath));
        Assert.Equal(MessagesText, Text(output, AddonBuilder.VassalMessagesPath));
        Assert.Equal(ConcessionValues, Text(output, VassalFixture.ValuesFile));
        Assert.Equal(ConcessionLocalisation, Utf8WithBom(output, AddonBuilder.VassalLocalisationPath));

        // The specialists' groups don't allow it at level I, so they get one 0 to 0 line per side and no level lines.
        var specialistGroups = Text(output, VassalFixture.SpecialistValuesFile);
        Assert.Equal(4, Count(specialistGroups, "modifier = { set = 0 agreement_preset = preset_faz_mining_concession } # Faz Addons"));
        Assert.DoesNotContain("specialist_faz_mining_concession", specialistGroups);
        foreach (var path in new[] { AddonBuilder.VassalTermsPath, AddonBuilder.VassalSpecialistsPath, AddonBuilder.VassalPerksPath, AddonBuilder.VassalMessagesPath, AddonBuilder.VassalTiersPath })
            Assert.False(output.Get(path)!.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
    }

    // ---- A type with bonuses only: the hidden term and its value, nothing of a specialist.

    static readonly SubjectType Ward = new("preset_faz_war_ward", "War Ward", "Guarded by the overlord's fleets.", "", "GFX_diplomacy_status_is_vassal",
        "preset_vassal", Contribution: [new(Strategic, -0.3, 0.3)],
        SubjectBonuses: [new("army_damage_mult", 0.15)],
        OverlordBonuses: [new("country_naval_cap_add", 10, Once: true)]);

    [Fact]
    public void A_type_with_bonuses_only_gets_the_term_its_value_and_its_conditions_in_the_preset_but_no_specialist()
    {
        var output = Build(new VassalTermsSettings(Types: [Ward]));

        Assert.Equal(["README.txt", AddonBuilder.VassalPresetsPath, VassalFixture.ValuesFile, VassalFixture.SpecialistValuesFile, AddonBuilder.VassalGroupsPath,
            AddonBuilder.VassalTermsPath, "descriptor.mod", AddonBuilder.VassalLocalisationPath], output.Files.Select(f => f.Path));
        Assert.Equal(TermsText + Lf, Text(output, AddonBuilder.VassalTermsPath));
        // Empty modifier blocks are left out: the overlord's bonus is a one-off.
        Assert.Equal(MarketFixture.LfText("""
            faz_conditions_war_ward = {
            	term = faz_subject_conditions
            	possible = { agreement_preset = preset_faz_war_ward }
            	target_modifier = { army_damage_mult = 0.15 }
            	unique_owner_modifier = { country_naval_cap_add = 10 }
            	extra_term_text_subject = faz_conditions_war_ward_text
            	extra_term_text_overlord = faz_conditions_war_ward_text
            }
            """) + Lf, Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Equal(MarketFixture.LfText("""
            preset_faz_war_ward = {
            	icon = "GFX_diplomacy_status_is_vassal"
            	term_data = {
            		discrete_terms = {
            			{ key = specialist_type value = specialist_none }
            			{ key = subject_loyalty value = subject_loyalty_effects }
            			{ key = protectorate value = subject_is_not_protectorate }
            			{ key = faz_subject_conditions value = faz_conditions_war_ward }
            		}
            	}
            	overlord_weight = { base = 50 }
            	subject_weight = { base = 50 }
            }
            """) + Lf, Text(output, AddonBuilder.VassalPresetsPath));
        Assert.Equal(MarketFixture.LfText("""
            l_english:
             preset_faz_war_ward:0 "War Ward"
             preset_faz_war_ward_desc:0 "Guarded by the overlord's fleets."
             preset_faz_war_ward_flavor_desc:0 ""
             faz_subject_conditions:0 "Conditions"
             faz_conditions_war_ward:0 "War Ward Conditions"
             faz_conditions_war_ward_text:0 "$MODIFIER$"
            """) + Lf, Utf8WithBom(output, AddonBuilder.VassalLocalisationPath));
        Assert.Contains("modifier = { set = -0.3 agreement_preset = preset_faz_war_ward } # Faz Addons", Text(output, VassalFixture.ValuesFile));
        Assert.DoesNotContain("specialist_tier = 2 } # Faz Addons", Text(output, VassalFixture.ValuesFile));
    }

    [Fact]
    public void The_extra_terms_text_is_only_given_for_a_side_with_bonuses()
    {
        var overlordOnly = Ward with { SubjectBonuses = null };
        var subjectOnly = Ward with { Key = "preset_faz_war_tithe", Name = "War Tithe", OverlordBonuses = null };

        var output = Build(new VassalTermsSettings(Types: [overlordOnly, subjectOnly]));

        Assert.Equal(MarketFixture.LfText("""
            faz_conditions_war_ward = {
            	term = faz_subject_conditions
            	possible = { agreement_preset = preset_faz_war_ward }
            	unique_owner_modifier = { country_naval_cap_add = 10 }
            	extra_term_text_overlord = faz_conditions_war_ward_text
            }

            faz_conditions_war_tithe = {
            	term = faz_subject_conditions
            	possible = { agreement_preset = preset_faz_war_tithe }
            	target_modifier = { army_damage_mult = 0.15 }
            	extra_term_text_subject = faz_conditions_war_tithe_text
            }
            """) + Lf, Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Equal(AddonBuilder.VassalText(overlordOnly, Files, Techs).Conditions + Lf + AddonBuilder.VassalText(subjectOnly, Files, Techs).Conditions,
            Text(output, AddonBuilder.VassalGroupsPath));
    }

    // ---- A type with levels only: liked by gestalts (no variants), disliked by none, two levels, bonuses at level II only, no level ranges.

    static readonly SubjectType Hive = new("preset_faz_hive_ward", "Hive Ward", "Minds in step.", "", "GFX_diplomacy_status_is_vassal", "preset_vassal",
        Contribution: [new(Basic, -0.15, 0.3, 0.15)],
        Levels: new SubjectLevels("bulwark", LikedEthic: "ethic_gestalt_consciousness", Steps: [new(), new(2.5, Subject: [new("ship_speed_mult", 0.1)])]));

    static readonly string HiveValueText = MarketFixture.LfText("""
        specialist_faz_hive_ward = {
        	term = specialist_type
        	triggered_loyalty_change = { trigger = { target = { OR = { has_ethic = ethic_gestalt_consciousness } } } loyalty_change = 5 ai_acceptance = { subject = 25 } }
        	activate_effect = { convert_to_specialist = specialist_faz_hive_ward }
        	potential = { agreement_preset = preset_faz_hive_ward }
        }
        """) + Lf;

    [Fact]
    public void A_type_with_levels_only_gets_its_specialist_and_a_line_per_level_but_no_bonuses_term()
    {
        var output = Build(new VassalTermsSettings(Types: [Hive]));

        Assert.Equal(["README.txt", AddonBuilder.VassalPresetsPath, VassalFixture.ValuesFile, VassalFixture.SpecialistValuesFile, AddonBuilder.VassalGroupsPath,
            AddonBuilder.VassalMessagesPath, AddonBuilder.VassalPerksPath, AddonBuilder.VassalSpecialistsPath, "descriptor.mod",
            AddonBuilder.VassalTiersPath, AddonBuilder.VassalLocalisationPath], output.Files.Select(f => f.Path));
        Assert.Equal(HiveValueText, Text(output, AddonBuilder.VassalGroupsPath));
        // Two Bulwark levels: the sprites of those two levels only.
        Assert.Equal(MarketFixture.LfText("""
            spriteTypes = {
            	spriteType = { name = "GFX_specialist_tier_specialist_faz_hive_ward_1_off" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_bulwark_1_off.dds" }
            	spriteType = { name = "GFX_specialist_tier_specialist_faz_hive_ward_1_on" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_bulwark_1_on.dds" }
            	spriteType = { name = "GFX_specialist_tier_specialist_faz_hive_ward_2_off" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_bulwark_2_off.dds" }
            	spriteType = { name = "GFX_specialist_tier_specialist_faz_hive_ward_2_on" textureFile = "gfx/interface/subjugation/specialist_tiers/specialist_tier_bulwark_2_on.dds" }
            }
            """) + Lf, Text(output, AddonBuilder.VassalTiersPath));
        // 2.5 years at 100 loyalty are 300 experience; level I has no perks.
        Assert.Equal(MarketFixture.LfText("""
            specialist_faz_hive_ward = {
            	icon = "GFX_diplomacy_specialist_subject_bulwark"
            	icon_large = "GFX_diplomacy_specialist_subject_bulwark_large"
            	preferred_ethic = ethic_gestalt_consciousness
            	base_conversion_time = 30
            	levels = {
            		{
            			experience_needed_for_next_level = 300
            			perks = { }
            		}
            		{
            			perks = { faz_hive_ward_2_subject }
            		}
            	}
            }
            """) + Lf, Text(output, AddonBuilder.VassalSpecialistsPath));
        Assert.Equal("faz_hive_ward_2_subject = { main_perk = yes subject_modifier = { ship_speed_mult = 0.1 } }" + Lf, Text(output, AddonBuilder.VassalPerksPath));
        Assert.Contains("key = " + (char)34 + "WE_LEVEL_UP_specialist_faz_hive_ward" + (char)34 + Lf + (char)9 + "icon = " + (char)34 + "GFX_message_bulwark_level_up" + (char)34,
            Text(output, AddonBuilder.VassalMessagesPath));
        Assert.Contains(Lf + MarketFixture.LfText("""
            			{ key = specialist_type value = specialist_faz_hive_ward }
            			{ key = subject_loyalty value = subject_loyalty_effects }
            			{ key = protectorate value = subject_is_not_protectorate }
            		}
            """), Text(output, AddonBuilder.VassalPresetsPath));
        // Level II without its own range repeats level I's.
        Assert.Contains(MarketFixture.LfText("""
            		modifier = { set = 0.3 agreement_preset = preset_faz_hive_ward } # Faz Addons
            		modifier = { set = 0.3 agreement_preset = preset_faz_hive_ward has_active_specialization = specialist_faz_hive_ward specialist_tier = 2 } # Faz Addons
            	}
            }
            """), Text(output, VassalFixture.ValuesFile));
        Assert.Equal(MarketFixture.LfText("""
            l_english:
             preset_faz_hive_ward:0 "Hive Ward"
             preset_faz_hive_ward_desc:0 "Minds in step."
             preset_faz_hive_ward_flavor_desc:0 ""
             specialist_faz_hive_ward:0 "Hive Ward"
             specialist_faz_hive_ward_desc:0 "Minds in step."
             specialist_faz_hive_ward_subject_modifier:0 "Hive Ward"
             specialist_faz_hive_ward_subject_modifier_desc:0 ""
             specialist_faz_hive_ward_overlord_modifier:0 "Hive Ward Advisory"
             specialist_faz_hive_ward_overlord_modifier_desc:0 ""
             faz_hive_ward_2_subject:0 "Hive Ward Bonuses II"
             MESSAGE_SUBJECT_LEVEL_UP_specialist_faz_hive_ward_TITLE:0 "Hive Ward Specialist Subject Leveled Up"
             MESSAGE_WE_LEVEL_UP_specialist_faz_hive_ward_TITLE:0 "Hive Ward $MESSAGE_WE_LEVEL_UP_TITLE$"
            """) + Lf, Utf8WithBom(output, AddonBuilder.VassalLocalisationPath));
        Assert.Null(output.Get(AddonBuilder.VassalTermsPath));
    }

    [Fact]
    public void A_group_level_I_gives_0_to_0_gets_its_one_line_whatever_its_later_levels_say()
    {
        var hive = Hive with
        {
            Contribution = [new(Basic, 0, 0), new(Strategic, 0, 0.3)],
            Levels = Hive.Levels! with { Steps = [new(), new(2.5, Subject: [new("ship_speed_mult", 0.1)], Contribution: [new(Basic, 0.3, 0.75)])] },
        };

        var values = Text(Build(new VassalTermsSettings(Types: [hive])), VassalFixture.ValuesFile);

        var basic = values[values.IndexOf("resource_subsidies_basic = {", StringComparison.Ordinal)..values.IndexOf("resource_subsidies_advanced = {", StringComparison.Ordinal)];
        Assert.Equal(2, Count(basic, "modifier = { set = 0 agreement_preset = preset_faz_hive_ward } # Faz Addons"));
        Assert.DoesNotContain("specialist_faz_hive_ward", basic);
        // Another group still gets its level lines.
        Assert.Contains("modifier = { set = 0.3 agreement_preset = preset_faz_hive_ward has_active_specialization = specialist_faz_hive_ward specialist_tier = 2 } # Faz Addons", values);
    }

    // ---- The game's Bulwark with level ranges. Groups with a level I range get a line for every later level after it, as SubjectRanges.AtEdit
    // says: in the tiered group its own ranges at levels II and III; in the OR-tiered group its own at level II and the game's at level III;
    // in the custom Rare group its level I range at level II (the group has no levels of its own) and its own at level III. Basic, without a
    // level I range, only gets the level II line, at the end. Levels are listed out of order on purpose.

    static readonly TypeEdit BulwarkEdit = new("preset_bulwark", [new(Tiers, -0.6, -0.15, -0.3), new(OrTiers, -0.75, 0.5), new(Rare, 0, 0.1)],
    [
        new(3, [new(Tiers, -0.75, -0.45), new(Rare, 0.05, 0.2)]),
        new(2, [new(Tiers, -0.6, -0.3), new(OrTiers, 0.2, 0.6), new(Basic, -0.75, -0.45)]),
    ]);

    static VassalTermsSettings BulwarkSettings() => new(Types: [Hive], BaseTypeEdits: [BulwarkEdit], Groups: [RareGroup with { ShownFor = null }]);

    [Fact]
    public void A_change_to_the_games_bulwark_with_levels_writes_its_effective_range_at_every_level_after_a_level_I_line()
    {
        var output = Build(BulwarkSettings());

        Assert.Equal(MarketFixture.LfText("""
            specialist_bulwark = {
            	term = specialist_type
            	triggered_loyalty_change = { trigger = { target = { is_militarist = yes } } loyalty_change = 5 }
            	activate_effect = {
            		convert_to_specialist = specialist_bulwark
            	}
            	potential = { agreement_preset = preset_bulwark }
            }
            specialist_scholar_role = {
            	term = specialist_type
            	activate_effect = { convert_to_specialist = specialist_scholarium }
            	potential = { agreement_preset = preset_scholarium }
            }

            resource_subsidies_or_tiers = {
            	term = resource_subsidies
            	resources = { exotic_gases }
            	resource_min = {
            		base = -0.75
            		modifier = {
            			set = 0.3
            			agreement_preset = preset_bulwark
            			has_active_specialization = specialist_bulwark
            			OR = {
            				specialist_tier = 2
            				specialist_tier = 3
            			}
            		}
            		modifier = {
            			set = 0.1
            			OR = {
            				agreement_preset = preset_bulwark
            				agreement_preset = preset_scholarium
            			}
            			specialist_tier = 3
            		}
            		modifier = { set = -0.75 agreement_preset = preset_bulwark } # Faz Addons
            		modifier = { set = 0.2 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            		modifier = { set = 0.1 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_hive_ward } # Faz Addons
            	}
            	resource_max = { # Faz Addons
            		modifier = { set = 0.5 agreement_preset = preset_bulwark } # Faz Addons
            		modifier = { set = 0.6 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            		modifier = { set = 0.75 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_hive_ward } # Faz Addons
            	} # Faz Addons
            }

            resource_subsidies_tiers = {
            	term = resource_subsidies
            	resources = { rare_crystals }
            	resource_min = {
            		base = -0.75
            		modifier = {
            			set = -0.3
            			agreement_preset = preset_bulwark
            		}
            		modifier = {
            			set = -0.45
            			agreement_preset = preset_bulwark
            			has_active_specialization = specialist_bulwark
            			specialist_tier = 2
            		}
            		modifier = { set = -0.6 agreement_preset = preset_bulwark } # Faz Addons
            		modifier = { set = -0.6 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            		modifier = { set = -0.75 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_hive_ward } # Faz Addons
            	}
            	resource_max = {
            		base = 0.75
            		modifier = {
            			set = -0.3
            			agreement_preset = preset_bulwark
            		}
            		modifier = {
            			set = -0.45
            			agreement_preset = preset_bulwark
            			has_active_specialization = specialist_bulwark
            			specialist_tier = 2
            		}
            		modifier = {
            			set = -0.6
            			agreement_preset = preset_bulwark
            			has_active_specialization = specialist_bulwark
            			specialist_tier = 3
            		}
            		modifier = {
            			set = 0.45
            			OR = {
            				agreement_preset = preset_vassal
            				agreement_preset = preset_scholarium
            			}
            		}
            		modifier = { set = -0.15 agreement_preset = preset_bulwark } # Faz Addons
            		modifier = { set = -0.3 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            		modifier = { set = -0.45 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_hive_ward } # Faz Addons
            	}
            }
            """), Text(output, VassalFixture.SpecialistValuesFile));

        // Basic: no level I range for Bulwark, so its level II line comes last, after the custom type's.
        var values = Text(output, VassalFixture.ValuesFile);
        Assert.Contains(MarketFixture.LfText("""
            			agreement_preset = preset_vassal
            		}
            		modifier = { set = -0.15 agreement_preset = preset_faz_hive_ward } # Faz Addons
            		modifier = { set = -0.15 agreement_preset = preset_faz_hive_ward has_active_specialization = specialist_faz_hive_ward specialist_tier = 2 } # Faz Addons
            		modifier = { set = -0.75 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            	}
            	resource_max = {
            """), values);
        Assert.Contains(MarketFixture.LfText("""
            		modifier = { set = 0.3 agreement_preset = preset_faz_hive_ward } # Faz Addons
            		modifier = { set = 0.3 agreement_preset = preset_faz_hive_ward has_active_specialization = specialist_faz_hive_ward specialist_tier = 2 } # Faz Addons
            		modifier = { set = -0.45 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            	}
            }

            resource_subsidies_advanced = {
            """), values);
        Assert.Equal(2, Count(values, "agreement_preset = preset_bulwark"));

        Assert.Equal(MarketFixture.LfText("""
            resource_subsidies_faz_rare = {
            	term = resource_subsidies
            	resources = { sr_zro sr_dark_matter sr_living_metal nanites }
            	subsidy_multiplier = 2
            	subsidy_monthly_multiplier = 5
            	resource_min = {
            		base = 0
            		modifier = { set = 0 agreement_preset = preset_bulwark }
            		modifier = { set = 0 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 }
            		modifier = { set = 0.05 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 }
            	}
            	resource_max = {
            		base = 0
            		modifier = { set = 0.1 agreement_preset = preset_bulwark }
            		modifier = { set = 0.1 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 }
            		modifier = { set = 0.2 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 }
            	}
            }
            """) + Lf + Lf + HiveValueText, Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Null(output.Get(VassalFixture.SpecialistPresetsFile)); // the defaults are the game's
    }

    [Fact]
    public void VassalText_of_a_built_in_group_previews_the_level_lines_too()
    {
        Assert.Equal(MarketFixture.LfText("""
            resource_subsidies_tiers = {
            	…
            	resource_min = {
            		…
            		modifier = { set = -0.6 agreement_preset = preset_bulwark } # Faz Addons
            		modifier = { set = -0.6 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            		modifier = { set = -0.75 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_hive_ward } # Faz Addons
            	}
            	resource_max = {
            		…
            		modifier = { set = -0.15 agreement_preset = preset_bulwark } # Faz Addons
            		modifier = { set = -0.3 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 } # Faz Addons
            		modifier = { set = -0.45 agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 3 } # Faz Addons
            		modifier = { set = 0 agreement_preset = preset_faz_hive_ward } # Faz Addons
            	}
            }
            """) + Lf, AddonBuilder.VassalText(Files.FindGroup(Tiers)!, BulwarkSettings(), Files, Techs));
    }

    [Fact]
    public void VassalText_of_a_custom_type_previews_its_preset_conditions_specialist_and_perks()
    {
        var text = AddonBuilder.VassalText(Concession, Files, Techs);

        Assert.Equal(ConcessionPresetText, text.Preset);
        Assert.Equal(ConditionsText, text.Conditions);
        Assert.Equal(SpecialistValueText, text.SpecialistValue);
        Assert.Equal(SpecialistText, text.Specialist);
        Assert.Equal(PerksText, text.Perks);
        Assert.Equal(text.Preset, AddonBuilder.VassalText(Concession, Files));
        Assert.Equal(RareLevelsText, AddonBuilder.VassalText(RareGroup, new VassalTermsSettings(Types: [Concession], Groups: [RareGroup]), Files, Techs));

        var plain = AddonBuilder.VassalText(AddonBuilderVassalTests.Mining, Files, Techs);
        Assert.Equal(AddonBuilderVassalTests.MiningText, plain.Preset);
        Assert.Equal(["", "", "", ""], new[] { plain.Conditions, plain.SpecialistValue, plain.Specialist, plain.Perks });

        // Written even with errors.
        var broken = Concession with { Levels = Concession.Levels! with { Icon = "nope" }, SubjectBonuses = [new("bad key", 1)] };
        Assert.Contains("icon = " + (char)34 + "GFX_diplomacy_specialist_subject_nope" + (char)34, AddonBuilder.VassalText(broken, Files, Techs).Specialist);
        Assert.Contains("target_modifier = { bad key = 1 }", AddonBuilder.VassalText(broken, Files, Techs).Conditions);
    }

    // ---- Errors, determinism, and players without names or modifiers.log

    [Fact]
    public void Types_and_type_changes_with_errors_in_their_bonuses_or_levels_are_left_out()
    {
        var valid = new VassalTermsSettings(Types: [Concession, Hive], BaseTypeEdits: [BulwarkEdit], Groups: [RareGroup]);
        var withBroken = new VassalTermsSettings(
            Types:
            [
                Concession with { Key = "preset_faz_broken", Name = "Broken", SubjectBonuses = [new("bad key", 1)] },
                Concession,
                Hive with { Key = "preset_faz_broken_levels", Name = "Broken levels", Levels = Hive.Levels! with { Icon = "nope" } },
                Hive,
            ],
            BaseTypeEdits:
            [
                new("preset_vassal", [new(Basic, -0.3, 0.6)], [new(2, [new(Basic, 0, 0.6)])]), // Vassal has no specialist
                new("preset_scholarium", [], [new(3, [new(Basic, 0, 0.3)])]),                  // Scholarium has 2 levels
                BulwarkEdit,
            ],
            Groups: [RareGroup]);

        var a = Build(valid);
        var b = Build(withBroken);

        Assert.Equal(a.Files.Select(f => f.Path), b.Files.Select(f => f.Path));
        for (var i = 0; i < a.Files.Count; i++) Assert.Equal(a.Files[i].Bytes, b.Files[i].Bytes);
        Assert.DoesNotContain("broken", Text(b, AddonBuilder.VassalGroupsPath));
    }

    [Fact]
    public void Builds_are_deterministic_and_the_same_with_or_without_names_and_this_pcs_modifiers_log()
    {
        // Session players build from the host's settings; a PC without modifiers.log (or other names) must still build the same bytes, and
        // a modifier missing from the list only warns.
        var settings = new VassalTermsSettings(
            Types: [Concession, Ward with { SubjectBonuses = [.. Ward.SubjectBonuses!, new("made_up_modifier", 0)] }, Hive],
            BaseTypeEdits: [BulwarkEdit],
            Groups: [RareGroup]);
        var reordered = settings with
        {
            Types = settings.Types!.Select(t => t with { Terms = t.Terms?.Reverse().ToDictionary(kv => kv.Key, kv => kv.Value) }).ToList(),
        };

        var a = Build(settings);
        var b = Build(reordered, Named, NamedTechs);
        var again = Build(settings);

        Assert.NotEqual(Techs.ModifiersFromLog, NamedTechs.ModifiersFromLog);
        Assert.Equal(12, a.Files.Count); // README, descriptor, the two edited values files, presets, groups and values, terms, messages, perks, specialists, tier sprites, localisation
        Assert.Equal(a.Files.Select(f => f.Path), b.Files.Select(f => f.Path));
        for (var i = 0; i < a.Files.Count; i++)
        {
            Assert.Equal(a.Files[i].Bytes, b.Files[i].Bytes);
            Assert.Equal(a.Files[i].Bytes, again.Files[i].Bytes);
        }
        Assert.Contains("target_modifier = { army_damage_mult = 0.15 made_up_modifier = 0 }", Text(a, AddonBuilder.VassalGroupsPath));
    }

    [Fact]
    public void Bonus_values_are_invariant_with_up_to_4_decimals_and_never_minus_0_and_years_round_to_whole_experience()
    {
        var type = Hive with
        {
            SubjectBonuses = [new("army_damage_mult", 0.123456), new("ship_speed_mult", -0.00001)],
            Levels = Hive.Levels! with { Steps = [new(), new(1.0042, Subject: [new("ship_speed_mult", 1e-5)])] },
        };

        var output = Build(new VassalTermsSettings(Types: [type]));

        Assert.Contains("target_modifier = { army_damage_mult = 0.1235 ship_speed_mult = 0 }", Text(output, AddonBuilder.VassalGroupsPath));
        Assert.Contains("experience_needed_for_next_level = 121" + Lf, Text(output, AddonBuilder.VassalSpecialistsPath));
        Assert.Contains("subject_modifier = { ship_speed_mult = 0 }", Text(output, AddonBuilder.VassalPerksPath));
    }
}
