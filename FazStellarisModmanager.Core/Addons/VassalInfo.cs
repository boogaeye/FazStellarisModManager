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
public sealed record AgreementTermValueInfo(string Key, string Name, string? Term, bool Locked);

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
/// winning definition's file, from the source <see cref="SourceName"/>.
/// </summary>
public sealed record PresetInfo(
    string Key, string Name, string Description, string Flavor,
    string? Icon, bool Hidden, string? Parent, bool AiProposes, string? SpecialistType,
    IReadOnlyList<PresetTerm> DiscreteTerms, IReadOnlyList<PresetResourceTerm> ResourceTerms,
    int? OverlordWeight, int? SubjectWeight,
    string? PotentialText,
    string SourceName, string FileName)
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
/// </summary>
public sealed record ResourceGroupInfo(
    string Key, string Name, IReadOnlyList<string> Resources,
    double? Weight, double? MonthlyMultiplier,
    string? PotentialText, bool Locked,
    double BaseMin, double BaseMax,
    GroupRangeInfo OtherRange, IReadOnlyDictionary<string, GroupRangeInfo> Ranges,
    string SourceName, string FileName)
{
    /// <summary>The range the game gives agreements of <paramref name="preset"/> (built-in or custom) in this group.</summary>
    public GroupRangeInfo RangeFor(string preset) => Ranges.TryGetValue(preset, out var range) ? range : OtherRange;
}

/// <summary>
/// A winning common/agreement_term_values or common/agreement_presets file: content-relative path, the source it comes from, its bytes as
/// read, and the keys it defines (file order, distinct).
/// </summary>
public sealed record AgreementFile(string Path, string SourceName, byte[] Bytes, IReadOnlyList<string> Keys);
