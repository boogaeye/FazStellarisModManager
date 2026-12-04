namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// The Contribution range of a resource group at a specialist level. Level I's range (the type's own <see cref="SubjectType.Contribution"/>)
/// is the base and says which groups the type allows; a later level takes the nearest explicit entry at or below it, else level I's. The
/// starting value is always level I's.
/// </summary>
public static class SubjectRanges
{
    /// <summary>The most levels a specialist type has.</summary>
    public const int MaxLevels = 3;

    /// <summary>
    /// The range of <paramref name="group"/> at <paramref name="level"/> (1 to <see cref="MaxLevels"/>) of a custom type whose level I range is
    /// <paramref name="first"/> and whose levels are <paramref name="steps"/> (index 0 is level I, whose own contribution is ignored); null when
    /// level I doesn't allow the group. Levels below 1 count as level I.
    /// </summary>
    public static GroupRange? At(IReadOnlyList<GroupRange>? first, IReadOnlyList<SubjectLevel>? steps, string group, int level) =>
        At(first, group, level, n => n >= 2 && n <= (steps?.Count ?? 0) ? Entry(steps![n - 1].Contribution, group) : null);

    /// <summary>
    /// The range of the game's <paramref name="game"/> group at <paramref name="level"/> (1 to 3) for an agreement of the built-in specialist
    /// <paramref name="preset"/> changed by <paramref name="first"/> (the edit's level I ranges) and <paramref name="levels"/> (its entries
    /// for levels II and III): the edit's entry for that level, else the game's own range at it. Never null. The starting value is the edit's
    /// level I one, else 0.
    /// </summary>
    public static GroupRange AtEdit(IReadOnlyList<GroupRange>? first, IReadOnlyList<LevelRanges>? levels, ResourceGroupInfo game, string preset, int level)
    {
        var n = Math.Clamp(level, 1, MaxLevels);
        var start = Entry(first, game.Key);
        var own = n == 1 ? start : Entry(levels?.FirstOrDefault(l => l.Level == n)?.Contribution, game.Key);
        if (own is not null) return own with { Group = game.Key, Default = start?.Default ?? own.Default };
        var range = game.RangeFor(preset, n);
        return new GroupRange(game.Key, range.Min, range.Max, start?.Default ?? 0);
    }

    static GroupRange? At(IReadOnlyList<GroupRange>? first, string group, int level, Func<int, GroupRange?> explicitAt)
    {
        if (Entry(first, group) is not { } start) return null;
        for (var n = Math.Min(level, MaxLevels); n >= 2; n--)
            if (explicitAt(n) is { } own) return start with { Min = own.Min, Max = own.Max };
        return start;
    }

    static GroupRange? Entry(IReadOnlyList<GroupRange>? ranges, string group) =>
        ranges?.FirstOrDefault(r => string.Equals(r.Group, group, StringComparison.OrdinalIgnoreCase));
}
