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
        var edits = new[] { new LevelRanges(3, [new GroupRange(Basic, 0.2, 0.45)]), new LevelRanges(2, [new GroupRange(Basic, 0.3, 0.6)]) };

        Assert.Equal(new GroupRange(Basic, 0.3, 0.75, 0.3), SubjectRanges.AtEdit(First, edits, Basic, 1));
        Assert.Equal(new GroupRange(Basic, 0.3, 0.6, 0.3), SubjectRanges.AtEdit(First, edits, Basic, 2));
        Assert.Equal(new GroupRange(Basic, 0.2, 0.45, 0.3), SubjectRanges.AtEdit(First, edits, Basic, 3));
        Assert.Equal(new GroupRange(Rare, 0, 0.5, 0.25), SubjectRanges.AtEdit(First, edits, Rare, 3));
        Assert.Equal(new GroupRange(Basic, 0.3, 0.75, 0.3), SubjectRanges.AtEdit(First, null, Basic, 3));
    }
}
