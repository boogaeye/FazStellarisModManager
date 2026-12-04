using FazStellarisModmanager.Core.Addons;

namespace FazStellarisModmanager.Tests;

/// <summary>The effective Contribution range of a group at a level: the nearest explicit entry at or below it, level I as the base.</summary>
public class SubjectRangesTests
{
    const string Basic = "resource_subsidies_basic";
    const string Rare = "resource_subsidies_faz_rare";

    static readonly GroupRange[] First = [new(Basic, 0.3, 0.75, 0.3), new(Rare, 0, 0.5, 0.25)];

    static SubjectLevel[] Steps(params IReadOnlyList<GroupRange>?[] contributions) =>
        contributions.Select((c, i) => new SubjectLevel(i == 0 ? 0 : 10 * i, Contribution: c)).ToArray();

    [Fact]
    public void Level_one_is_the_types_own_range()
    {
        Assert.Equal(new GroupRange(Basic, 0.3, 0.75, 0.3), SubjectRanges.At(First, Steps(null, [new GroupRange(Basic, 0.3, 0.6)]), Basic, 1));
        Assert.Equal(new GroupRange(Rare, 0, 0.5, 0.25), SubjectRanges.At(First, null, Rare, 1));
        Assert.Equal(new GroupRange(Basic, 0.3, 0.75, 0.3), SubjectRanges.At(First, null, Basic, 0));
    }

    [Fact]
    public void A_later_level_without_an_entry_takes_the_nearest_one_below()
    {
        var steps = Steps(null, [new GroupRange(Basic, 0.3, 0.6, 0.9)], null);

        // The starting value is always level I's.
        Assert.Equal(new GroupRange(Basic, 0.3, 0.6, 0.3), SubjectRanges.At(First, steps, Basic, 2));
        Assert.Equal(new GroupRange(Basic, 0.3, 0.6, 0.3), SubjectRanges.At(First, steps, Basic, 3));
        // Another group has no entry: level I's.
        Assert.Equal(new GroupRange(Rare, 0, 0.5, 0.25), SubjectRanges.At(First, steps, Rare, 3));
    }

    [Fact]
    public void The_nearest_entry_at_or_below_wins_over_earlier_ones()
    {
        var steps = Steps(null, [new GroupRange(Basic, 0.3, 0.6)], [new GroupRange(Basic, 0.2, 0.45)]);

        Assert.Equal(new GroupRange(Basic, 0.3, 0.6, 0.3), SubjectRanges.At(First, steps, Basic, 2));
        Assert.Equal(new GroupRange(Basic, 0.2, 0.45, 0.3), SubjectRanges.At(First, steps, Basic, 3));
    }

    [Fact]
    public void Level_ones_own_step_entry_is_ignored()
    {
        Assert.Equal(new GroupRange(Basic, 0.3, 0.75, 0.3), SubjectRanges.At(First, Steps([new GroupRange(Basic, 0, 0.1)], null), Basic, 2));
    }

    [Fact]
    public void A_level_one_range_of_0_to_0_is_not_allowed_at_any_level_whatever_the_later_entries()
    {
        GroupRange[] first = [new(Basic, 0, 0)];
        var steps = Steps(null, [new GroupRange(Basic, 0.3, 0.75)], [new GroupRange(Basic, 0.1, 0.5)]);

        Assert.Equal(new GroupRange(Basic, 0, 0), SubjectRanges.At(first, steps, Basic, 2));
        Assert.Equal(new GroupRange(Basic, 0, 0), SubjectRanges.At(first, steps, Basic, 3));
        Assert.True(SubjectRanges.IsNotAllowed(first[0]));
        Assert.True(SubjectRanges.IsNotAllowed(new GroupRange(Basic, -0.0000001, 0.0000001)));
        Assert.False(SubjectRanges.IsNotAllowed(new GroupRange(Basic, 0, 0.05)));
    }

    [Fact]
    public void A_custom_group_in_a_change_to_a_game_specialist_takes_the_levels_entry_else_level_ones()
    {
        GroupRange[] first = [new(Rare, 0, 0.1, 0.05)];
        LevelRanges[] levels = [new(3, [new GroupRange(Rare, 0.05, 0.2)]), new(2, [])];

        Assert.Equal(new GroupRange(Rare, 0, 0.1, 0.05), SubjectRanges.AtEditCustom(first, levels, Rare, 1));
        Assert.Equal(new GroupRange(Rare, 0, 0.1, 0.05), SubjectRanges.AtEditCustom(first, levels, Rare, 2));
        Assert.Equal(new GroupRange(Rare, 0.05, 0.2, 0.05), SubjectRanges.AtEditCustom(first, levels, Rare, 3)); // the starting value is level I's
        // Without a level I range only the level's own.
        Assert.Equal(new GroupRange(Rare, 0.05, 0.2), SubjectRanges.AtEditCustom(null, levels, Rare, 3));
        Assert.Null(SubjectRanges.AtEditCustom(null, levels, Rare, 2));
    }

    [Fact]
    public void A_level_entry_without_ranges_counts_as_none()
    {
        Assert.False(SubjectRanges.HasLevelRanges(null));
        Assert.False(SubjectRanges.HasLevelRanges([]));
        Assert.False(SubjectRanges.HasLevelRanges([new LevelRanges(2, []), new LevelRanges(3, null!)]));
        Assert.True(SubjectRanges.HasLevelRanges([new LevelRanges(2, []), new LevelRanges(3, [new GroupRange(Basic, 0, 0.5)])]));
    }

    [Fact]
    public void A_group_the_type_does_not_allow_has_no_range()
    {
        var steps = Steps(null, [new GroupRange("resource_subsidies_strategic", 0, 0.5)]);

        Assert.Null(SubjectRanges.At(First, steps, "resource_subsidies_strategic", 2));
        Assert.Null(SubjectRanges.At(null, steps, Basic, 1));
    }

    [Fact]
    public void Groups_match_regardless_of_case_and_missing_steps_fall_back()
    {
        Assert.Equal(new GroupRange(Basic, 0.3, 0.6, 0.3), SubjectRanges.At(First, Steps(null, [new GroupRange(Basic.ToUpperInvariant(), 0.3, 0.6)]), Basic, 2));
        Assert.Equal(new GroupRange(Basic, 0.3, 0.75, 0.3), SubjectRanges.At(First, Steps((IReadOnlyList<GroupRange>?)null), Basic, 3));
    }

    [Fact]
    public void Edits_of_base_game_types_work_the_same_way_with_their_level_entries()
    {
        var game = Game.FindGroup("resource_subsidies_tiers")!;
        var key = game.Key;
        GroupRange[] first = [new(key, -0.5, -0.1, -0.2)];
        var edits = new[] { new LevelRanges(3, [new GroupRange(key, -0.7, -0.4)]) };

        // The edit's entry for the level, else the game's own range at it (tier 2: -0.45 to -0.45); the starting value is the edit's.
        Assert.Equal(new GroupRange(key, -0.5, -0.1, -0.2), SubjectRanges.AtEdit(first, edits, game, "preset_bulwark", 1));
        Assert.Equal(new GroupRange(key, -0.45, -0.45, -0.2), SubjectRanges.AtEdit(first, edits, game, "preset_bulwark", 2));
        Assert.Equal(new GroupRange(key, -0.7, -0.4, -0.2), SubjectRanges.AtEdit(first, edits, game, "preset_bulwark", 3));
    }

    [Fact]
    public void An_edit_with_a_level_entry_but_no_level_one_entry_keeps_the_games_level_one_range()
    {
        var game = Game.FindGroup("resource_subsidies_tiers")!;

        Assert.Equal(new GroupRange(game.Key, -0.3, -0.3), SubjectRanges.AtEdit(null, [new LevelRanges(2, [new GroupRange(game.Key, -0.6, -0.4)])], game, "preset_bulwark", 1));
        Assert.Equal(new GroupRange(game.Key, -0.6, -0.4), SubjectRanges.AtEdit(null, [new LevelRanges(2, [new GroupRange(game.Key, -0.6, -0.4)])], game, "preset_bulwark", 2));
        Assert.Equal(new GroupRange(game.Key, -0.3, -0.6), SubjectRanges.AtEdit(null, null, game, "preset_bulwark", 3));
    }

    static readonly VassalCatalog Game = Build();

    static VassalCatalog Build()
    {
        using var f = FazStellarisModmanager.Tests.TestUtil.VassalFixture.GameWithSpecialists();
        return f.VassalCatalog();
    }
}
