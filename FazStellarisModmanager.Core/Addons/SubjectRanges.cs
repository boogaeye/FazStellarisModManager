namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// The Contribution range of a resource group at a specialist level. Level I's range (the type's own <see cref="SubjectType.Contribution"/>)
/// is the base and says which groups the type allows (one it has no range for, or a range of 0 to 0, isn't allowed at any level); a later
/// level takes the nearest explicit entry at or below it, else level I's. The starting value is always level I's. The rules the editor,
/// the validator and the build share live here.
/// </summary>
public static class SubjectRanges
{
    /// <summary>The most levels a specialist type has.</summary>
    public const int MaxLevels = 3;

    /// <summary>
    /// The range of <paramref name="group"/> at <paramref name="level"/> (1 to <see cref="MaxLevels"/>) of a custom type whose level I range is
    /// <paramref name="first"/> and whose levels are <paramref name="steps"/> (index 0 is level I, whose own contribution is ignored). Null
    /// when level I has no range for the group; when level I's range is 0 to 0 (see <see cref="IsNotAllowed"/>), that range at every level,
    /// whatever the later levels say, as the group isn't allowed. Levels below 1 count as level I.
    /// </summary>
    public static GroupRange? At(IReadOnlyList<GroupRange>? first, IReadOnlyList<SubjectLevel>? steps, string group, int level) =>
        At(first, group, level, n => n >= 2 && n <= (steps?.Count ?? 0) ? Entry(steps![n - 1].Contribution, group) : null);

    /// <summary>A range of 0 to 0: the group isn't allowed (to a custom type at level I, at any level).</summary>
    public static bool IsNotAllowed(GroupRange range) => Math.Abs(range.Min) < Tolerance && Math.Abs(range.Max) < Tolerance;

    /// <summary>
    /// A change to a game specialist has level ranges: a level entry with at least one range (one without counts as no entry, for the
    /// editor, the validator and the build alike).
    /// </summary>
    public static bool HasLevelRanges(IReadOnlyList<LevelRanges>? levels) => levels?.Any(l => l.Contribution is { Count: > 0 }) == true;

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
        var own = n == 1 ? start : LevelEntry(levels, game.Key, n);
        if (own is not null) return own with { Group = game.Key, Default = start?.Default ?? own.Default };
        var range = game.RangeFor(preset, n);
        return new GroupRange(game.Key, range.Min, range.Max, start?.Default ?? 0);
    }

    /// <summary>
    /// The range of a custom <paramref name="group"/> (which has no ranges per level in the game) at <paramref name="level"/> (1 to 3) for an
    /// agreement of a built-in specialist changed by <paramref name="first"/> and <paramref name="levels"/>, as in <see cref="AtEdit"/>: the
    /// change's entry for that level, else its level I range; null without either. The starting value is the level I one, else the entry's.
    /// </summary>
    public static GroupRange? AtEditCustom(IReadOnlyList<GroupRange>? first, IReadOnlyList<LevelRanges>? levels, string group, int level)
    {
        var n = Math.Clamp(level, 1, MaxLevels);
        var start = Entry(first, group);
        var own = n == 1 ? null : LevelEntry(levels, group, n);
        return own is null ? start : own with { Group = group, Default = start?.Default ?? own.Default };
    }

    /// <summary>
    /// The range of the game's <paramref name="game"/> group at <paramref name="level"/> (1 to 3; level I below) for agreements of the
    /// built-in <paramref name="preset"/> as the game gives it, on the steps and ordered (see <see cref="Snap"/>), with the contribution an
    /// agreement starts at: the preset's value for the group (see <see cref="StartTerm"/>), on the steps and within level I's range. The
    /// editor shows it as the game's, and the validator takes it for the game's own data.
    /// </summary>
    public static GroupRange GameRange(PresetInfo preset, ResourceGroupInfo game, int level = 1)
    {
        var (low, high) = Ends(game.RangeFor(preset.Key));
        var start = Math.Clamp(Snap(StartTerm(preset, game.Key)), low, high);
        var (min, max) = level <= 1 ? (low, high) : Ends(game.RangeFor(preset.Key, level));
        return new GroupRange(game.Key, min, max, start);
    }

    /// <summary>The contribution agreements of <paramref name="preset"/> start at in <paramref name="group"/> (any case), as written; 0 when it has none.</summary>
    public static double StartTerm(PresetInfo preset, string group) =>
        preset.ResourceTerms.LastOrDefault(t => string.Equals(t.Group, group, StringComparison.OrdinalIgnoreCase))?.Value ?? 0;

    /// <summary>A fraction on the game's contribution steps: the nearest multiple of 5% between -75% and 75% (never -0).</summary>
    public static double Snap(double fraction)
    {
        if (!double.IsFinite(fraction)) return 0;
        var clamped = Math.Clamp(fraction, VassalCatalog.MinContribution, VassalCatalog.MaxContribution);
        var snapped = Math.Round(Math.Round(clamped / VassalCatalog.ContributionStep) * VassalCatalog.ContributionStep, 2);
        return snapped == 0 ? 0 : snapped;
    }

    // A range's ends on the steps, lower first, whichever the game writes first.
    static (double Low, double High) Ends(GroupRangeInfo range) => (Snap(Math.Min(range.Min, range.Max)), Snap(Math.Max(range.Min, range.Max)));

    const double Tolerance = 1e-6;

    // A change's range for a group at a level: in the first entry for the level that has one.
    static GroupRange? LevelEntry(IReadOnlyList<LevelRanges>? levels, string group, int level) =>
        (levels ?? []).Where(l => l.Level == level).Select(l => Entry(l.Contribution, group)).FirstOrDefault(r => r is not null);

    static GroupRange? At(IReadOnlyList<GroupRange>? first, string group, int level, Func<int, GroupRange?> explicitAt)
    {
        if (Entry(first, group) is not { } start) return null;
        if (IsNotAllowed(start)) return start;
        for (var n = Math.Min(level, MaxLevels); n >= 2; n--)
            if (explicitAt(n) is { } own) return start with { Min = own.Min, Max = own.Max };
        return start;
    }

    static GroupRange? Entry(IReadOnlyList<GroupRange>? ranges, string group) =>
        ranges?.FirstOrDefault(r => string.Equals(r.Group, group, StringComparison.OrdinalIgnoreCase));
}
