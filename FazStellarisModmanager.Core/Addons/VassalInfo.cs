namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// One term of common/agreement_terms as the current list loads it: key, localised name (else the key), <see cref="TermType"/> as written
/// (discrete, discrete_number, specialist_type, resource; null when absent), whether the negotiation screen hides it, and its values (the
/// term values naming it, in load order).
/// </summary>
public sealed record AgreementTermInfo(string Key, string Name, string? TermType, bool Hidden, IReadOnlyList<AgreementTermValueInfo> Values)
{
    /// <summary>A resource term: Contribution, whose values are the resource groups.</summary>
    public bool IsResource => string.Equals(TermType, "resource", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// One value of common/agreement_term_values: key, localised name (else the key) and the term it belongs to (as written; null when absent).
/// <see cref="Locked"/>: its potential names an agreement preset (outside NOT and NOR), so only that preset's agreements offer it, as with the
/// specialists and the protectorate.
/// </summary>
public sealed record AgreementTermValueInfo(string Key, string Name, string? Term, bool Locked)
{
    /// <summary>
    /// The presets its possible excludes (case as written, each once): from the entries at the top level of possible, a
    /// "NOT = { agreement_preset = P }" holding only that entry, alone or inside a custom_tooltip (the game's "Not allowed for … preset."), and
    /// a "NOR = { agreement_preset = P … }" holding only such entries. Other shapes are ignored. Empty without them.
    /// </summary>
    public IReadOnlyList<string> NotAllowedFor { get; init; } = [];
}

/// <summary>A discrete term of a preset's term_data and the value it starts at.</summary>
public sealed record PresetTerm(string Key, string Value);

/// <summary>A resource term of a preset's term_data: the resource group (term value) and the contribution it starts at.</summary>
public sealed record PresetResourceTerm(string Group, double Value);

/// <summary>
/// One preset of common/agreement_presets (a subject type) as the current list loads it (the last definition of the key). Texts are localised
/// (<see cref="Name"/> falls back to the key, the others to ""). <see cref="Icon"/> is the icon sprite; a specialist preset without one gets
/// its specialist's GFX_diplomacy_specialist_subject_ sprite. <see cref="SpecialistType"/> is the specialist (the preset's specialist_type, else
/// its specialist_type term other than specialist_none), or null. The weight bases are null when absent or not numbers.
/// <see cref="PotentialText"/> is the raw text inside its potential block, with LF line endings and the file's own @variables replaced by
/// their values, so it can be copied into another file (null without one). <see cref="FileName"/> is the content-relative path of the
/// winning definition's file, from the source <see cref="SourceName"/>. <see cref="Specialist"/> is the key of the specialist type its
/// specialist_type term value turns the subject into (the value's convert_to_specialist, else the value's own key); null for specialist_none,
/// a missing term and a value the mod list doesn't define.
/// </summary>
public sealed record PresetInfo(
    string Key, string Name, string Description, string Flavor,
    string? Icon, bool Hidden, string? Parent, bool AiProposes, string? SpecialistType,
    IReadOnlyList<PresetTerm> DiscreteTerms, IReadOnlyList<PresetResourceTerm> ResourceTerms,
    int? OverlordWeight, int? SubjectWeight,
    string? PotentialText,
    string SourceName, string FileName,
    string? Specialist = null)
{
    /// <summary>Shown on the Addons tab as a built-in subject type: not hidden and not a variant of another preset.</summary>
    public bool Shown => !Hidden && Parent is null;
}

/// <summary>
/// A subject type's contribution range for one resource group as the game evaluates it (fractions). <see cref="Tiered"/>: it also depends on
/// something besides the preset, such as the specialist tier, so the range shown is the one without those conditions.
/// </summary>
public sealed record GroupRangeInfo(double Min, double Max, bool Tiered);

/// <summary>
/// One resource group: a value of the Contribution term (resource_subsidies) as the current list loads it. Numbers are resolved through
/// scripted variables: <see cref="Weight"/> is subsidy_multiplier and <see cref="MonthlyMultiplier"/> subsidy_monthly_multiplier, null when
/// absent or not numbers. <see cref="PotentialText"/> and <see cref="Locked"/> are as for presets and term values. <see cref="BaseMin"/> and
/// <see cref="BaseMax"/> are the bases of resource_min and resource_max (the game's limits when absent). Effective ranges: <see cref="Ranges"/>
/// holds the range of each preset its modifiers name; every other preset gets <see cref="OtherRange"/> (see <see cref="RangeFor"/>).
/// <see cref="TierRanges"/> holds, for each preset with specialist_tier modifiers, its ranges at levels II and III (see <see cref="RangeFor(string, int)"/>).
/// </summary>
public sealed record ResourceGroupInfo(
    string Key, string Name, IReadOnlyList<string> Resources,
    double? Weight, double? MonthlyMultiplier,
    string? PotentialText, bool Locked,
    double BaseMin, double BaseMax,
    GroupRangeInfo OtherRange, IReadOnlyDictionary<string, GroupRangeInfo> Ranges,
    string SourceName, string FileName,
    IReadOnlyDictionary<string, IReadOnlyList<GroupRangeInfo>>? TierRanges = null)
{
    /// <summary>The range the game gives agreements of <paramref name="preset"/> (built-in or custom) in this group, at specialist level I.</summary>
    public GroupRangeInfo RangeFor(string preset) => Ranges.TryGetValue(preset, out var range) ? range : OtherRange;

    /// <summary>
    /// The range at specialist <paramref name="level"/> (1 to 3; others are clamped): the modifiers that name the preset, the plain ones and
    /// those with "specialist_tier = level", applied together in file order, the last match winning. A preset without tier modifiers has the
    /// same range at every level.
    /// </summary>
    public GroupRangeInfo RangeFor(string preset, int level) =>
        Math.Clamp(level, 1, 3) is var n && n >= 2 && TierRanges?.GetValueOrDefault(preset) is { } tiers && n - 2 < tiers.Count
            ? tiers[n - 2]
            : RangeFor(preset);
}

/// <summary>
/// One specialist subject type of common/specialist_subject_types as the current list loads it (the last definition of the key; the engine's
/// "any" is no specialist). <see cref="Name"/> is localised, else the key. <see cref="Icon"/>, <see cref="IconLarge"/> and
/// <see cref="PreferredEthic"/> are as written (null when absent). <see cref="LevelCount"/> is the number of levels; <see cref="LevelXp"/> has one
/// entry per level, its experience_needed_for_next_level with scripted variables resolved (null on the last level, or when absent or not a number).
/// A subject earns 120 experience per year at 100 loyalty.
/// </summary>
public sealed record SpecialistInfo(
    string Key, string Name, string? Icon, string? IconLarge, string? PreferredEthic, int LevelCount, IReadOnlyList<double?> LevelXp);

/// <summary>
/// A winning common/agreement_term_values or common/agreement_presets file: content-relative path, the source it comes from, its bytes as
/// read, and the keys it defines (file order, distinct).
/// </summary>
public sealed record AgreementFile(string Path, string SourceName, byte[] Bytes, IReadOnlyList<string> Keys);
