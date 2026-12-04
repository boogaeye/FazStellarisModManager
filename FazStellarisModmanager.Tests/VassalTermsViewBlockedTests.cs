using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>
/// The Vassal Terms editor's helpers for blocked term values, the full diplomatic weight switch and perk names: blocking and allowing a value
/// (refusing the starting value and a term's last allowed value), the blocked count, what a new type copies from a built-in one, perk names
/// and their placeholder, and the preview of the lines added to the game's term values.
/// </summary>
public class VassalTermsViewBlockedTests
{
    const string Wars = "joins_subject_wars";
    const string Expand = "subject_expand";
    const string LinesHeading = "# Lines added to the game's term values";

    // Added to the synthetic game: the game's hidden diplomatic weight value, a value of Expansion two presets can't use, and a term whose values
    // Ward can't use (in the game's shapes, one in another case, its starting value too, and a value locked to a preset).
    const string Terms = """
        naval_capacity = { term_type = discrete hidden = yes }
        joins_subject_wars = { term_type = discrete }
        """;

    const string Values = """
        naval_cap_unmodified = {
        	term = naval_capacity
        	possible = { NOR = { agreement_preset = preset_satrapy agreement_preset = preset_doctrinal_proxy } }
        	target_modifier = { diplo_weight_mult = -0.5 }
        }
        subject_expand_slowly = {
        	term = subject_expand
        	possible = { NOR = { agreement_preset = preset_ward agreement_preset = preset_satrapy } }
        }
        joins_subject_wars_none = {
        	term = joins_subject_wars
        	possible = {
        		custom_tooltip = { fail_text = not_allowed_for_ward NOT = { agreement_preset = preset_ward } }
        	}
        }
        joins_subject_wars_defensive = {
        	term = joins_subject_wars
        	possible = { NOT = { agreement_preset = preset_ward } }
        }
        joins_subject_wars_offensive = {
        	term = joins_subject_wars
        	possible = { NOT = { agreement_preset = PRESET_WARD } }
        }
        joins_subject_wars_all = { term = joins_subject_wars }
        joins_subject_wars_guarded = {
        	term = joins_subject_wars
        	potential = { agreement_preset = preset_guard }
        	possible = { NOT = { agreement_preset = preset_ward } }
        }
        """;

    const string Presets = """
        preset_ward = {
        	term_data = {
        		discrete_terms = {
        			{ key = joins_subject_wars value = joins_subject_wars_defensive }
        			{ key = subject_expand value = subject_can_expand }
        		}
        	}
        }
        preset_satrapy = {
        	term_data = { discrete_terms = { { key = subject_expand value = subject_can_expand } } }
        }
        """;

    static readonly VassalCatalog Game = Build();

    static VassalCatalog Build()
    {
        using var f = VassalFixture.Game()
            .Mod("Test mod", "common/agreement_terms/20_test.txt", MarketFixture.LfText(Terms))
            .Mod("Test mod", "common/agreement_term_values/20_test.txt", MarketFixture.LfText(Values))
            .Mod("Test mod", "common/agreement_presets/20_test.txt", MarketFixture.LfText(Presets));
        var catalog = f.VassalCatalog(VassalFixture.Names());
        Assert.Empty(f.Warnings);
        return catalog;
    }

    // A custom type starting at Defensive in Joins Subject Wars, not setting Expansion, blocking the values given.
    static SubjectType Type(params string[] blocked) => new("preset_faz_ward", "Ward", "", "", "GFX_diplomacy_status_is_vassal", "",
        Terms: new Dictionary<string, string> { [Wars] = "joins_subject_wars_defensive" },
        Blocked: blocked.Length == 0 ? null : blocked);

    static ValueBlockState State(SubjectType type, string term, string value) => VassalTermsView.BlockState(type, Game, term, value);

    // ---- Blocking and allowing a value

    [Theory]
    [InlineData("joins_subject_wars_defensive")]
    [InlineData("JOINS_SUBJECT_WARS_DEFENSIVE")]
    public void The_starting_value_cannot_be_blocked_and_its_chip_says_why(string value)
    {
        var type = Type();

        var state = State(type, Wars, value);

        Assert.Equal(new ValueBlockState(Blocked: false, Start: true, VassalTermsView.StartCantBeBlocked), state);
        Assert.False(state.CanToggle);
        Assert.Same(type, VassalTermsView.ToggleBlocked(type, Game, Wars, value));
    }

    [Fact]
    public void Blocking_adds_the_catalogs_key_last_and_allowing_takes_it_out_in_any_case()
    {
        var type = VassalTermsView.ToggleBlocked(Type(), Game, Wars, "joins_subject_wars_offensive");
        type = VassalTermsView.ToggleBlocked(type, Game, Wars, "JOINS_SUBJECT_WARS_NONE");

        Assert.Equal(["joins_subject_wars_offensive", "joins_subject_wars_none"], type.Blocked!);
        Assert.Equal(new ValueBlockState(Blocked: true, Start: false, null), State(type, Wars, "joins_subject_wars_none"));
        Assert.True(State(type, Wars, "joins_subject_wars_none").CanToggle);
        Assert.Equal(new ValueBlockState(Blocked: false, Start: false, null), State(type, Wars, "joins_subject_wars_all"));

        // Listed twice in another case: allowing it takes both out, and the last one out leaves none.
        var twice = type with { Blocked = [.. type.Blocked!, "Joins_Subject_Wars_Offensive"] };
        var allowed = VassalTermsView.ToggleBlocked(twice, Game, Wars, "joins_subject_wars_offensive");
        Assert.Equal(["joins_subject_wars_none"], allowed.Blocked!);
        Assert.Null(VassalTermsView.ToggleBlocked(allowed, Game, Wars, "joins_subject_wars_none").Blocked);
    }

    [Fact]
    public void A_terms_last_allowed_value_cannot_be_blocked_with_or_without_a_starting_value()
    {
        // Expansion isn't set; Expansion Guarded is locked to a preset, so it doesn't count as allowed.
        var expand = Type("subject_can_expand", "subject_cannot_expand");
        Assert.Equal(new ValueBlockState(Blocked: false, Start: false, VassalTermsView.LastCantBeBlocked), State(expand, Expand, "subject_expand_slowly"));
        Assert.Same(expand, VassalTermsView.ToggleBlocked(expand, Game, Expand, "subject_expand_slowly"));

        // Joins Subject Wars keeps its starting value, so every other value can be blocked.
        var wars = VassalTermsView.ToggleBlocked(Type("joins_subject_wars_none", "joins_subject_wars_offensive"), Game, Wars, "joins_subject_wars_all");
        Assert.Equal(["joins_subject_wars_none", "joins_subject_wars_offensive", "joins_subject_wars_all"], wars.Blocked!);

        // Without a starting value, Defensive is then the last one.
        var unset = VassalTermsView.SetTerm(wars, Wars, null);
        Assert.Equal(new ValueBlockState(Blocked: false, Start: false, VassalTermsView.LastCantBeBlocked), State(unset, Wars, "joins_subject_wars_defensive"));
        Assert.Same(unset, VassalTermsView.ToggleBlocked(unset, Game, Wars, "joins_subject_wars_defensive"));
    }

    [Theory]
    [InlineData(Wars, "joins_subject_wars_guarded")] // locked to a preset
    [InlineData(Expand, "joins_subject_wars_none")]   // another term's
    [InlineData(Wars, "made_up_value")]
    [InlineData("subject_loyalty", "subject_loyalty_effects")] // a hidden term's
    [InlineData("naval_capacity", "naval_cap_unmodified")]     // a hidden term's
    public void A_value_it_cannot_block_is_refused(string term, string value)
    {
        var type = Type();

        var state = State(type, term, value);

        Assert.False(state.Blocked);
        Assert.False(state.CanToggle);
        Assert.Same(type, VassalTermsView.ToggleBlocked(type, Game, term, value));
    }

    [Fact]
    public void Allowing_is_always_possible_even_for_a_blocked_starting_value()
    {
        var type = Type("joins_subject_wars_defensive");

        Assert.Equal(new ValueBlockState(Blocked: true, Start: true, null), State(type, Wars, "joins_subject_wars_defensive"));
        Assert.Null(VassalTermsView.ToggleBlocked(type, Game, Wars, "joins_subject_wars_defensive").Blocked);
    }

    [Fact]
    public void Unblockable_keys_are_the_blocked_keys_that_cannot_be_blocked_once_each_in_blocked_order()
    {
        var type = Type("made_up_value", "joins_subject_wars_none", "NAVAL_CAP_UNMODIFIED", "Made_Up_Value", "joins_subject_wars_guarded", "", "subject_loyalty_effects");

        Assert.Equal(["made_up_value", "NAVAL_CAP_UNMODIFIED", "joins_subject_wars_guarded", "subject_loyalty_effects"], VassalTermsView.UnblockableKeys(type, Game));
        Assert.Empty(VassalTermsView.UnblockableKeys(Type(), Game));
        Assert.Empty(VassalTermsView.UnblockableKeys(Type("joins_subject_wars_none"), Game));
    }

    [Fact]
    public void Unblock_drops_the_key_in_any_case_and_leaves_none_when_it_was_the_last()
    {
        var type = Type("made_up_value", "joins_subject_wars_none", "MADE_UP_VALUE");

        var left = VassalTermsView.Unblock(type, "Made_Up_Value");

        Assert.Equal(["joins_subject_wars_none"], left.Blocked!);
        Assert.Null(VassalTermsView.Unblock(Type("made_up_value"), "made_up_value").Blocked);
        Assert.Null(VassalTermsView.Unblock(Type(), "made_up_value").Blocked);
        Assert.Empty(VassalTermsView.UnblockableKeys(left, Game));
    }

    [Fact]
    public void The_blocked_count_counts_each_value_it_can_block_once()
    {
        Assert.Equal(0, VassalTermsView.BlockedCount(Type(), Game));
        Assert.Equal(2, VassalTermsView.BlockedCount(Type("joins_subject_wars_none", "JOINS_SUBJECT_WARS_NONE", "made_up_value", "joins_subject_wars_guarded",
            "subject_loyalty_effects", "naval_cap_unmodified", "", "subject_expand_slowly"), Game));
    }

    // ---- New and copied types

    static SubjectType CopyOf(string preset) => VassalTermsView.NewType(new VassalTermsSettings(), Game, Game.FindPreset(preset));

    [Fact]
    public void A_type_copied_from_a_built_in_one_blocks_the_values_the_game_keeps_from_it_but_its_starting_values()
    {
        var ward = CopyOf("preset_ward");

        // In the game's order of terms (Expansion first), then of values; Defensive, its starting value, and the locked value aren't blocked.
        Assert.Equal(["subject_expand_slowly", "joins_subject_wars_none", "joins_subject_wars_offensive"], ward.Blocked!);
        Assert.False(ward.FullDiplomaticWeight);
        Assert.Equal("joins_subject_wars_defensive", VassalTermsView.TermValue(ward, Wars));
        Assert.DoesNotContain(VassalValidator.Validate(ward, new VassalTermsSettings(Types: [ward]), Game, TechAddonCatalog.Empty),
            i => i.Field == nameof(SubjectType.Terms));

        Assert.Equal(["subject_cannot_expand"], CopyOf("preset_tributary").Blocked!);
        var vassal = CopyOf("preset_vassal");
        Assert.Null(vassal.Blocked);
        Assert.False(vassal.FullDiplomaticWeight);
        var blank = VassalTermsView.NewType(new VassalTermsSettings(), Game, null);
        Assert.Null(blank.Blocked);
        Assert.False(blank.FullDiplomaticWeight);
    }

    [Fact]
    public void A_type_copied_from_a_built_in_one_the_game_spares_the_diplomatic_weight_penalty_keeps_its_full_diplomatic_weight()
    {
        var satrapy = CopyOf("preset_satrapy");

        Assert.True(satrapy.FullDiplomaticWeight);
        Assert.Equal(["subject_expand_slowly"], satrapy.Blocked!);
    }

    [Fact]
    public void A_copy_of_a_custom_type_keeps_its_blocked_values_and_its_full_diplomatic_weight()
    {
        var source = Type("joins_subject_wars_none") with { FullDiplomaticWeight = true };

        var copy = VassalTermsView.CopyType(new VassalTermsSettings(Types: [source]), Game, source);

        Assert.Equal(["joins_subject_wars_none"], copy.Blocked!);
        Assert.True(copy.FullDiplomaticWeight);
    }

    // ---- Perk names

    // Ward with two levels: bonuses for the subject at level I, for the overlord at level II (whose perk is named).
    static SubjectType Specialist() => Type() with
    {
        Levels = new SubjectLevels("bulwark", Steps:
        [
            new SubjectLevel(Subject: [new Bonus("pop_happiness", 0.1)]),
            new SubjectLevel(10, Overlord: [new Bonus("country_unity_produces_mult", 0.05)], OverlordPerk: "Shield Lords"),
        ]),
    };

    [Fact]
    public void A_perk_name_is_stored_as_typed_for_its_level_and_side()
    {
        var type = VassalTermsView.SetPerkName(Specialist(), 1, overlord: false, " Shield Bearers ");

        var steps = type.Levels!.Steps!;
        Assert.Equal((" Shield Bearers ", ""), (steps[0].SubjectPerk, steps[0].OverlordPerk));
        Assert.Equal(("", "Shield Lords"), (steps[1].SubjectPerk, steps[1].OverlordPerk));
        Assert.Equal("Shield Bearers", VassalValidator.PerkName(type, 1, overlord: false));

        var cleared = VassalTermsView.SetPerkName(type, 2, overlord: true, "");
        Assert.Equal("", cleared.Levels!.Steps![1].OverlordPerk);
        Assert.Equal("Ward Advisory II", VassalValidator.PerkName(cleared, 2, overlord: true));

        // A level it hasn't, and a type without levels, stay the same.
        Assert.Same(type, VassalTermsView.SetPerkName(type, 3, overlord: false, "Named"));
        var plain = Type();
        Assert.Same(plain, VassalTermsView.SetPerkName(plain, 1, overlord: false, "Named"));
    }

    [Fact]
    public void The_placeholder_of_a_perk_name_is_the_generated_name_whatever_the_level_is_named()
    {
        var type = Specialist();

        Assert.Equal("Ward Bonuses I", VassalTermsView.GeneratedPerkName(type, 1, overlord: false));
        Assert.Equal("Ward Advisory II", VassalTermsView.GeneratedPerkName(type, 2, overlord: true));
        Assert.Equal("Shield Lords", VassalValidator.PerkName(type, 2, overlord: true));
    }

    [Fact]
    public void A_perk_name_is_kept_when_its_bonuses_are_removed()
    {
        var type = VassalTermsView.SetPerkName(Specialist(), 1, overlord: false, "Shield Bearers");

        var without = VassalTermsView.EditBonuses(type, 1, overlord: false, _ => []);

        Assert.Null(without.Levels!.Steps![0].Subject);
        Assert.Equal("Shield Bearers", without.Levels.Steps[0].SubjectPerk);
    }

    // ---- The preview

    [Fact]
    public void The_preview_lists_the_lines_added_to_the_games_term_values_last()
    {
        var lf = ((char)10).ToString();
        var text = new VassalTypeText("preset_x = { }" + lf, "", "", "", "faz_x_1_subject = { }" + lf, "a_value: NOT = { agreement_preset = preset_x }" + lf);

        Assert.Equal(string.Join(lf,
            "# " + AddonBuilder.VassalPresetsPath, "preset_x = { }", "",
            "# " + AddonBuilder.VassalPerksPath, "faz_x_1_subject = { }", "",
            LinesHeading, "a_value: NOT = { agreement_preset = preset_x }", ""), VassalTermsView.GeneratedText(text));
        Assert.DoesNotContain(LinesHeading, VassalTermsView.GeneratedText(text with { GameLines = "" }));

        // From the build: a type blocking a value and keeping its full diplomatic weight.
        var type = Type("joins_subject_wars_none") with { FullDiplomaticWeight = true };
        Assert.EndsWith(string.Join(lf, LinesHeading,
                "joins_subject_wars_none: custom_tooltip = { fail_text = faz_not_allowed_ward NOT = { agreement_preset = preset_faz_ward } } # Faz Addons",
                "naval_cap_unmodified: NOT = { agreement_preset = preset_faz_ward } # Faz Addons", ""),
            VassalTermsView.GeneratedText(AddonBuilder.VassalText(type, Game, TechAddonCatalog.Empty)));
    }
}
