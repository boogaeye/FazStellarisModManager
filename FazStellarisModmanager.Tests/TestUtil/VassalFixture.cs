using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Tests.TestUtil;

/// <summary>
/// A small synthetic Overlord for the vassal terms catalog, validator and builder: agreement terms, term values (four resource groups, the
/// first two with preset modifiers in the base game's layout), presets (a plain one, a tributary, a specialist with a tier-dependent range,
/// a protectorate, a hidden one and an AI variant in its own file), subject sprites and strategic resources. Not real game data.
/// </summary>
public static class VassalFixture
{
    public const string TermsFile = "common/agreement_terms/00_agreement_terms.txt";
    public const string ValuesFile = "common/agreement_term_values/00_agreement_term_values.txt";
    public const string PresetsFile = "common/agreement_presets/00_agreement_presets.txt";
    public const string AiPresetsFile = "common/agreement_presets/01_agreement_presets_ai.txt";
    public const string ResourcesFile = "common/strategic_resources/00_strategic_resources.txt";
    public const string SpritesFile = "interface/diplomacy.gfx";

    public const string Terms = """
        specialist_type = {
        	term_type = specialist_type
        	hidden = yes
        }
        subject_expand = { term_type = discrete }
        resource_subsidies = { term_type = resource }
        joins_overlord_wars = { term_type = discrete }
        subject_holdings_limit = { term_type = discrete_number }
        protectorate = { term_type = discrete hidden = yes }
        subject_loyalty = { term_type = discrete hidden = yes }
        """;

    public const string Values = """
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
        	}
        	resource_max = {
        		modifier = { set = 0.6 has_country_flag = rich }
        	}
        }

        resource_subsidies_strategic = {
        	term = resource_subsidies
        	resources = { volatile_motes exotic_gases rare_crystals }
        	subsidy_multiplier = 1.5
        	resource_min = { base = @subsidy_minimum }
        	resource_max = { base = @subsidy_maximum }
        }

        resource_subsidies_unity = {
        	term = resource_subsidies
        	resources = { unity }
        	potential = { agreement_preset = preset_purger }
        }
        """;

    public const string Presets = """
        @tech_threshold = 0.4
        @guard_weight = 50

        preset_vassal = {
        	icon = "GFX_diplomacy_status_is_vassal"
        	term_data = {
        		discrete_terms = {
        			{
        				key = specialist_type
        				value = specialist_none
        			}
        			{
        				key = subject_expand
        				value = subject_can_expand
        			}
        			{
        				key = joins_overlord_wars
        				value = joins_overlord_wars_all
        			}
        		}
        	}
        	overlord_weight = { base = 100 }
        	subject_weight = { base = 25 }
        	potential = {
        		from = { is_megacorp = no }
        		tech_unlocked_ratio = { who = from ratio >= @tech_threshold }
        	}
        }

        preset_tributary = {
        	icon = "GFX_diplomacy_status_is_tributary"
        	term_data = {
        		discrete_terms = {
        			{ key = subject_expand value = subject_can_expand }
        		}
        		resource_terms = {
        			{ key = resource_subsidies_basic value = 0.3 }
        		}
        	}
        	overlord_weight = { base = 90 }
        	should_ai_use_for_proposals = no
        	potential = { always = yes }
        }

        preset_guard = {
        	specialist_type = specialist_guard
        	term_data = {
        		resource_terms = {
        			{ key = resource_subsidies_basic value = -0.3 }
        		}
        		discrete_terms = {
        			{ key = specialist_type value = specialist_guard }
        		}
        	}
        	overlord_weight = {
        		base = @guard_weight
        		modifier = { add = 50 is_militarist = yes }
        	}
        }

        preset_protectorate = {
        	icon = "GFX_diplomacy_status_is_protectorate"
        	term_data = {
        		discrete_terms = {
        			{ key = protectorate value = subject_is_protectorate }
        		}
        	}
        }

        preset_release = {
        	hidden = yes
        	should_ai_use_for_proposals = no
        }
        """;

    public const string AiPresets = """
        @tech_threshold = 0.6

        preset_vassal_ai = {
        	parent = preset_vassal
        	icon = "GFX_diplomacy_status_is_vassal"
        	hidden = yes
        	potential = { tech_unlocked_ratio = { who = from ratio >= @tech_threshold } }
        }
        """;

    public const string Resources = """
        energy = { category = basic }
        minerals = { category = basic }
        food = { category = basic }
        alloys = { category = advanced }
        consumer_goods = { category = advanced }
        volatile_motes = { category = strategic }
        exotic_gases = { category = strategic }
        rare_crystals = { category = strategic }
        sr_dark_matter = { category = rare }
        sr_zro = { category = rare }
        sr_living_metal = { category = rare }
        nanites = { category = rare }
        unity = { category = other }
        """;

    public const string Sprites = """
        spriteTypes = {
        	spriteType = {
        		name = "GFX_diplomacy_status_is_vassal"
        		texturefile = "gfx/interface/icons/diplomacy/diplomacy_isvassal.dds"
        	}
        	spriteType = {
        		name = "GFX_diplomacy_status_is_tributary"
        		texturefile = "gfx/interface/icons/diplomacy/diplomacy_istributary.dds"
        	}
        	spriteType = {
        		name = "GFX_diplomacy_status_is_protectorate"
        		texturefile = "gfx/interface/icons/diplomacy/diplomacy_isprotectorate.dds"
        	}
        	spriteType = {
        		name = "GFX_diplomacy_specialist_subject_guard"
        		texturefile = "gfx/interface/icons/diplomacy/diplomacy_specialist_subject_guard.dds"
        	}
        	spriteType = {
        		name = "GFX_diplomacy_has_vassal"
        		texturefile = "gfx/interface/icons/diplomacy/diplomacy_hasvassal.dds"
        	}
        }
        """;

    /// <summary>The synthetic game as the base game of a new fixture; add mods before reading it.</summary>
    public static MarketFixture Game() => new MarketFixture()
        .Base(TermsFile, Terms)
        .Base(ValuesFile, Values)
        .Base(PresetsFile, Presets)
        .Base(AiPresetsFile, AiPresets)
        .Base(ResourcesFile, Resources)
        .Base(SpritesFile, Sprites);

    public const string SpecialistTypesFile = "common/specialist_subject_types/00_specialist_subject_types.txt";
    public const string SpecialistPerksFile = "common/specialist_subject_perks/00_specialist_subject_perks.txt";
    public const string SpecialistValuesFile = "common/agreement_term_values/10_specialists.txt";
    public const string SpecialistPresetsFile = "common/agreement_presets/10_specialists.txt";
    public const string SpecialistSpritesFile = "interface/specialists.gfx";
    public const string EthicsFile = "common/ethics/00_ethics.txt";

    /// <summary>The specialist types in the base game's layout: file variables for the XP, <c>any</c>, and levels as nameless blocks.</summary>
    public const string SpecialistTypes = """
        @level_2_xp_cost = 1200
        @level_3_xp_cost = 3600
        @specialist_base_conversion_time = 30

        # Do NOT rename, in use by code
        any = { }

        specialist_bulwark = {
        	icon = "GFX_diplomacy_specialist_subject_bulwark"
        	icon_large = "GFX_diplomacy_specialist_subject_bulwark_large"
        	preferred_ethic = ethic_militarist
        	base_conversion_time = @specialist_base_conversion_time
        	levels = {
        		{
        			experience_needed_for_next_level = @level_2_xp_cost
        			perks = { bulwark_1_modifier bulwark_1_overlord_modifier }
        		}
        		{
        			experience_needed_for_next_level = @level_3_xp_cost
        			perks = { bulwark_2_modifier }
        		}
        		{
        			perks = { bulwark_3_modifier }
        		}
        	}
        }

        specialist_scholarium = {
        	icon = "GFX_diplomacy_specialist_subject_scholarium"
        	icon_large = "GFX_diplomacy_specialist_subject_scholarium_large"
        	levels = {
        		{
        			experience_needed_for_next_level = 600
        			perks = { scholarium_1_modifier }
        		}
        		{
        			perks = { scholarium_2_modifier }
        		}
        	}
        }
        """;

    public const string SpecialistPerks = """
        bulwark_1_modifier = { main_perk = yes subject_modifier = { ship_speed_mult = 0.1 } }
        bulwark_1_overlord_modifier = { overlord_modifier = { country_unity_produces_mult = 0.05 } }
        bulwark_2_modifier = { main_perk = yes subject_modifier = { ship_speed_mult = 0.2 } }
        bulwark_3_modifier = { main_perk = yes subject_modifier = { ship_speed_mult = 0.3 } }
        scholarium_1_modifier = { main_perk = yes subject_modifier = { pop_happiness = 0.1 } }
        scholarium_2_modifier = { main_perk = yes subject_modifier = { pop_happiness = 0.2 } }
        """;

    /// <summary>The specialist term values, and a tiered resource group in the layout of the game's Bulwark ranges.</summary>
    public const string SpecialistValues = """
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
        	}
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
        	}
        }
        """;

    /// <summary>Presets whose specialist is the value's own key (Bulwark), a convert_to_specialist of another key, an unknown value and none.</summary>
    public const string SpecialistPresets = """
        preset_bulwark = {
        	term_data = {
        		resource_terms = { { key = resource_subsidies_tiers value = -0.3 } }
        		discrete_terms = { { key = specialist_type value = specialist_bulwark } }
        	}
        }
        preset_scholarium = {
        	term_data = {
        		discrete_terms = { { key = specialist_type value = specialist_scholar_role } }
        	}
        }
        preset_mystery = {
        	term_data = {
        		discrete_terms = { { key = specialist_type value = specialist_unheard_of } }
        	}
        }
        preset_plain = {
        	term_data = {
        		discrete_terms = { { key = specialist_type value = specialist_none } }
        	}
        }
        """;

    /// <summary>The three specialist sprites and their large variants.</summary>
    public const string SpecialistSprites = """
        spriteTypes = {
        	spriteType = { name = "GFX_diplomacy_specialist_subject_bulwark" texturefile = "gfx/b.dds" }
        	spriteType = { name = "GFX_diplomacy_specialist_subject_bulwark_large" texturefile = "gfx/bl.dds" }
        	spriteType = { name = "GFX_diplomacy_specialist_subject_scholarium" texturefile = "gfx/s.dds" }
        	spriteType = { name = "GFX_diplomacy_specialist_subject_scholarium_large" texturefile = "gfx/sl.dds" }
        	spriteType = { name = "GFX_diplomacy_specialist_subject_prospectorium" texturefile = "gfx/p.dds" }
        }
        """;

    public const string Ethics = """
        ethic_militarist = { fanatic_variant = ethic_fanatic_militarist }
        ethic_fanatic_militarist = { regular_variant = ethic_militarist }
        ethic_materialist = { fanatic_variant = ethic_fanatic_materialist }
        ethic_fanatic_materialist = { regular_variant = ethic_materialist }
        ethic_spiritualist = { }
        ethic_gestalt_consciousness = { }
        """;

    public const string ModifiersLog = """
        Printing Modifier Definitions:
        - ship_speed_mult, Category: Ships
        - country_unity_produces_mult, Category: Countries
        - pop_happiness, Category: Pops
        - federation_cohesion_add, Category: Federations
        """;

    /// <summary>
    /// The game with specialists added: Bulwark (three levels) and Scholarium (two) with their perks, term values and presets, a group with
    /// per-tier ranges for Bulwark, the specialist sprites and a few ethics. The sprite file lacks the large Prospectorium sprite.
    /// </summary>
    public static MarketFixture GameWithSpecialists() => Game()
        .Base(SpecialistTypesFile, SpecialistTypes)
        .Base(SpecialistPerksFile, SpecialistPerks)
        .Base(SpecialistValuesFile, SpecialistValues)
        .Base(SpecialistPresetsFile, SpecialistPresets)
        .Base(SpecialistSpritesFile, SpecialistSprites)
        .Base(EthicsFile, Ethics);

    /// <summary>English names for some of the presets, groups, terms and values.</summary>
    public static Localisation Names()
    {
        var loc = new Localisation();
        loc.AddText(MarketFixture.LfText("""
            l_english:
             preset_vassal:0 "Vassal"
             preset_vassal_desc:0 "A §Ysubject§! with few rights."
             preset_vassal_flavor_desc:0 "Little self-rule."
             preset_tributary:0 "Tributary"
             preset_guard:0 "Guard"
             resource_subsidies:0 "Contribution"
             resource_subsidies_basic:1 "Basic"
             resource_subsidies_advanced:1 "Advanced"
             subject_expand:0 "Expansion"
             subject_can_expand:1 "Expansion Permitted"
            """));
        return loc;
    }
}
