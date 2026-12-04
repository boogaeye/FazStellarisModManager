using System.Globalization;
using System.Text.RegularExpressions;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// A problem with a custom subject type or resource group, or with a change to a built-in one (levels as for techs). <see cref="Field"/> is
/// the name of the settings record's property it is about; <see cref="Group"/> is the resource group of the contribution range it is about,
/// when it is about one.
/// </summary>
public sealed record VassalIssue(TechIssueLevel Level, string Field, string Message, string? Group = null);

/// <summary>The issues of every item of the vassal terms settings (errors first), per list in settings order.</summary>
public sealed record VassalCheck(
    IReadOnlyList<IReadOnlyList<VassalIssue>> Types,
    IReadOnlyList<IReadOnlyList<VassalIssue>> TypeEdits,
    IReadOnlyList<IReadOnlyList<VassalIssue>> Groups,
    IReadOnlyList<IReadOnlyList<VassalIssue>> GroupEdits);

/// <summary>What Faz Addons builds of the vassal terms settings: the items without errors, each list in settings order.</summary>
public sealed record VassalBuild(
    IReadOnlyList<SubjectType> Types,
    IReadOnlyList<TypeEdit> TypeEdits,
    IReadOnlyList<ResourceGroup> Groups,
    IReadOnlyList<GroupEdit> GroupEdits)
{
    public bool IsEmpty => Types.Count == 0 && TypeEdits.Count == 0 && Groups.Count == 0 && GroupEdits.Count == 0;
}

/// <summary>
/// Checks the vassal terms settings against the current game (<see cref="VassalCatalog"/>). Errors depend only on the mod files and the
/// settings, so every player of a session gets the same ones (the ethics come from the mod files too); an item with an error is left out of
/// the build, and so is a type or a type change that uses a custom group left out. Warnings never change the build; those about modifiers
/// depend on this PC's modifier list, as for techs.
/// </summary>
public static class VassalValidator
{
    public const string TypePrefix = "preset_faz_";
    public const string GroupPrefix = "resource_subsidies_faz_";

    /// <summary>The most levels a specialist type has.</summary>
    public const int MaxLevels = SubjectRanges.MaxLevels;

    /// <summary>The most years at 100 loyalty a level can take.</summary>
    public const double MaxYears = 500;

    /// <summary>The game's specialist icons a custom specialist type may use: GFX_diplomacy_specialist_subject_&lt;icon&gt; and _large.</summary>
    public static readonly IReadOnlyList<string> SpecialistIcons = ["bulwark", "scholarium", "prospectorium"];

    /// <summary>The key of the specialist type (and of its specialist_type term value) the build makes for a custom type with levels.</summary>
    public static string SpecialistKey(string typeKey) => "specialist_faz_" + Slug(typeKey);

    /// <summary>The key of the hidden term value that gives a custom type its bonuses.</summary>
    public static string ConditionsKey(string typeKey) => "faz_conditions_" + Slug(typeKey);

    /// <summary>The key of the perk of <paramref name="level"/> (1 to 3) that gives the subject's (or the overlord's) level bonuses.</summary>
    public static string PerkKey(string typeKey, int level, bool overlord) => $"faz_{Slug(typeKey)}_{level}_{(overlord ? "overlord" : "subject")}";

    /// <summary>The localisation key of the tooltip a value a custom type blocks shows ("Not allowed for … preset.").</summary>
    public static string NotAllowedKey(string typeKey) => "faz_not_allowed_" + Slug(typeKey);

    /// <summary>The game's hidden term value that gives most subjects −50% diplomatic weight; <see cref="SubjectType.FullDiplomaticWeight"/> excludes a type from it.</summary>
    public const string DiplomaticWeightValue = "naval_cap_unmodified";

    /// <summary>The hidden term <see cref="DiplomaticWeightValue"/> belongs to in the game.</summary>
    public const string DiplomaticWeightTerm = "naval_capacity";

    /// <summary>
    /// A term value a custom type can block (any case): a value of a term custom types set (one the negotiation screen shows, other than
    /// Contribution) that isn't locked to a preset: exactly the values the editor's term choices offer (they use this too).
    /// </summary>
    public static bool IsBlockable(VassalCatalog catalog, string valueKey) =>
        !string.IsNullOrEmpty(valueKey) && catalog.FindTermValue(valueKey) is { Locked: false, Term: { } term }
        && catalog.FindTerm(term) is { Hidden: false, IsResource: false };

    /// <summary>
    /// The name of the perk of a custom type's <paramref name="level"/> (1 to 3) for the subject's (or the overlord's) bonuses: the level's
    /// <see cref="SubjectLevel.SubjectPerk"/> (or <see cref="SubjectLevel.OverlordPerk"/>) trimmed, else "&lt;Name&gt; Bonuses I" ("&lt;Name&gt;
    /// Advisory I" for the overlord) with the level in Roman numerals.
    /// </summary>
    public static string PerkName(SubjectType type, int level, bool overlord)
    {
        var steps = type.Levels?.Steps ?? [];
        var step = level >= 1 && level <= steps.Count ? steps[level - 1] : null;
        return (overlord ? step?.OverlordPerk : step?.SubjectPerk)?.Trim() is { Length: > 0 } name
            ? name
            : type.Name + (overlord ? " Advisory " : " Bonuses ") + Roman(level);
    }

    // The part of a custom type's key after preset_faz_.
    static string Slug(string typeKey) => typeKey.StartsWith(TypePrefix, StringComparison.Ordinal) ? typeKey[TypePrefix.Length..] : typeKey;

    /// <summary>The hidden terms every generated subject type gets, in this order; custom types can't set hidden terms themselves.</summary>
    public static readonly IReadOnlyList<PresetTerm> ForcedTerms =
    [
        new("specialist_type", "specialist_none"),
        new("subject_loyalty", "subject_loyalty_effects"),
        new("protectorate", "subject_is_not_protectorate"),
    ];

    static readonly Regex KeyPattern = new("^[a-z0-9_]+$", RegexOptions.Compiled);

    // Doubles from sliders and JSON land a little off the 5% steps.
    const double Tolerance = 1e-9;

    const string StepRule = "values must be multiples of 5% between -75% and 75%.";

    /// <summary>
    /// Every issue of <paramref name="type"/>, errors first, as one of the settings' types (found by reference, else by value; a type that isn't
    /// in the list is checked as if it were added to it).
    /// </summary>
    public static IReadOnlyList<VassalIssue> Validate(SubjectType type, VassalTermsSettings settings, VassalCatalog catalog, TechAddonCatalog techs)
    {
        var (all, i) = With(settings.Types, type);
        return Check(settings with { Types = all }, catalog, techs).Types[i];
    }

    /// <summary>Every issue of a custom resource group, as for <see cref="Validate(SubjectType, VassalTermsSettings, VassalCatalog, TechAddonCatalog)"/>.</summary>
    public static IReadOnlyList<VassalIssue> Validate(ResourceGroup group, VassalTermsSettings settings, VassalCatalog catalog, TechAddonCatalog techs)
    {
        var (all, i) = With(settings.Groups, group);
        return Check(settings with { Groups = all }, catalog, techs).Groups[i];
    }

    /// <summary>Every issue of a change to a built-in type, as for <see cref="Validate(SubjectType, VassalTermsSettings, VassalCatalog, TechAddonCatalog)"/>.</summary>
    public static IReadOnlyList<VassalIssue> Validate(TypeEdit edit, VassalTermsSettings settings, VassalCatalog catalog, TechAddonCatalog techs)
    {
        var (all, i) = With(settings.BaseTypeEdits, edit);
        return Check(settings with { BaseTypeEdits = all }, catalog, techs).TypeEdits[i];
    }

    /// <summary>Every issue of a change to a built-in group, as for <see cref="Validate(SubjectType, VassalTermsSettings, VassalCatalog, TechAddonCatalog)"/>.</summary>
    public static IReadOnlyList<VassalIssue> Validate(GroupEdit edit, VassalTermsSettings settings, VassalCatalog catalog, TechAddonCatalog techs)
    {
        var (all, i) = With(settings.BaseGroupEdits, edit);
        return Check(settings with { BaseGroupEdits = all }, catalog, techs).GroupEdits[i];
    }

    /// <summary>The items without errors, in settings order: what Faz Addons builds.</summary>
    public static VassalBuild Buildable(VassalTermsSettings settings, VassalCatalog catalog, TechAddonCatalog techs)
    {
        var check = Check(settings, catalog, techs);
        return new VassalBuild(
            Kept(settings.Types, check.Types), Kept(settings.BaseTypeEdits, check.TypeEdits),
            Kept(settings.Groups, check.Groups), Kept(settings.BaseGroupEdits, check.GroupEdits));
    }

    /// <summary>Every issue of every item, errors first; an item is built exactly when it has no errors.</summary>
    public static VassalCheck Check(VassalTermsSettings settings, VassalCatalog catalog, TechAddonCatalog techs)
    {
        var types = settings.Types ?? [];
        var typeEdits = settings.BaseTypeEdits ?? [];
        var groups = settings.Groups ?? [];
        var groupEdits = settings.BaseGroupEdits ?? [];

        var typeIssues = types.Select((t, i) => TypeErrors(t, i, types, groups, catalog, techs)).ToList();
        var typeEditIssues = typeEdits.Select((e, i) => TypeEditErrors(e, i, typeEdits, groups, catalog)).ToList();
        var groupIssues = groups.Select((g, i) => GroupErrors(g, i, types, groups, catalog)).ToList();
        var groupEditIssues = groupEdits.Select((e, i) => GroupEditErrors(e, i, groupEdits, catalog)).ToList();

        ResourceClashes(groups, groupEdits, groupIssues, groupEditIssues, catalog);
        var groupOk = groupIssues.Select(NoErrors).ToArray();
        for (var i = 0; i < types.Count; i++) LeftOutGroups(types[i].Contribution, groups, groupOk, catalog, typeIssues[i]);
        for (var i = 0; i < typeEdits.Count; i++)
        {
            LeftOutGroups(typeEdits[i].Contribution, groups, groupOk, catalog, typeEditIssues[i]);
            foreach (var level in typeEdits[i].Levels ?? [])
                LeftOutGroups(level.Contribution, groups, groupOk, catalog, typeEditIssues[i], $"Level {level.Level}: ");
        }

        for (var i = 0; i < types.Count; i++) typeIssues[i].AddRange(TypeWarnings(types[i], groups, catalog, techs));
        for (var i = 0; i < typeEdits.Count; i++)
        {
            typeEditIssues[i].AddRange(TypeEditWarnings(typeEdits[i], catalog));
            typeEditIssues[i].AddRange(TypeEditLevelWarnings(typeEdits[i], catalog));
        }
        for (var i = 0; i < groups.Count; i++) groupIssues[i].AddRange(GroupWarnings(groups[i].Resources ?? [], groups[i].Weight));
        for (var i = 0; i < groupEdits.Count; i++) groupEditIssues[i].AddRange(GroupWarnings(groupEdits[i].Resources, groupEdits[i].Weight));

        return new VassalCheck(typeIssues, typeEditIssues, groupIssues, groupEditIssues);
    }

    static List<VassalIssue> TypeErrors(SubjectType t, int self, IReadOnlyList<SubjectType> types, IReadOnlyList<ResourceGroup> groups, VassalCatalog c,
        TechAddonCatalog techs)
    {
        var issues = new List<VassalIssue>();
        KeyErrors(t.Key, TypePrefix, Others(types.Count, self).Any(i => SameKey(types[i].Key, t.Key)), "Another custom subject type uses this key.", c, issues);
        if (string.IsNullOrWhiteSpace(t.Name)) issues.Add(Error(nameof(SubjectType.Name), "The name is empty."));
        if (c.FindSprite(t.Icon) is null)
            issues.Add(Error(nameof(SubjectType.Icon), t.Icon.Length == 0 ? "No icon is chosen." : $"Unknown icon '{t.Icon}': it isn't a subject icon sprite."));
        foreach (var (term, value) in (t.Terms ?? new Dictionary<string, string>()).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (TermError(term, value ?? "", c) is { } message) issues.Add(Error(nameof(SubjectType.Terms), message));
        BlockErrors(t, c, issues);
        RangeErrors(t.Contribution, groups, c, issues);
        if (t.RequirementsFrom.Length > 0 && c.FindPreset(t.RequirementsFrom) is null)
            issues.Add(Error(nameof(SubjectType.RequirementsFrom), $"Unknown subject type '{t.RequirementsFrom}' to copy the requirements from."));
        BonusErrors(t.SubjectBonuses, nameof(SubjectType.SubjectBonuses), onceCounts: false, "", issues);
        BonusErrors(t.OverlordBonuses, nameof(SubjectType.OverlordBonuses), onceCounts: true, "", issues);
        LevelErrors(t, groups, c, techs, issues);
        DerivedKeyErrors(t, self, types, c, issues);
        return issues;
    }

    // A bonus needs a valid modifier key and a finite value, and a modifier may be listed once (an overlord's, once for each subject and once
    // more as a one-off; a level's perks have no such difference).
    static void BonusErrors(IReadOnlyList<Bonus>? bonuses, string field, bool onceCounts, string prefix, List<VassalIssue> issues)
    {
        var seen = new Dictionary<(string Key, bool Once), string>();
        foreach (var b in bonuses ?? [])
        {
            if (ModifierChecks.Error(b.Modifier, b.Value, "A bonus has no modifier.") is { } message)
            {
                issues.Add(Error(field, prefix + message));
                continue;
            }
            if (seen.TryGetValue((b.Modifier.ToLowerInvariant(), onceCounts && b.Once), out var first))
                issues.Add(Error(field, $"{prefix}{first} is listed twice."));
            else
                seen[(b.Modifier.ToLowerInvariant(), onceCounts && b.Once)] = b.Modifier;
        }
    }

    // The levels of a specialist type: how many, the icon and its sprites, the liked and disliked ethic, the years, the bonuses and the ranges.
    static void LevelErrors(SubjectType t, IReadOnlyList<ResourceGroup> groups, VassalCatalog c, TechAddonCatalog techs, List<VassalIssue> issues)
    {
        if (t.Levels is not { } levels) return;
        const string field = nameof(SubjectType.Levels);
        var steps = levels.Steps ?? [];
        if (steps.Count is 0 or > MaxLevels) issues.Add(Error(field, $"A specialist type has 1 to {MaxLevels} levels."));
        if (!SpecialistIcons.Contains(levels.Icon, StringComparer.Ordinal))
            issues.Add(Error(field, $"Unknown specialist icon '{levels.Icon}': use {string.Join(", ", SpecialistIcons.SkipLast(1))} or {SpecialistIcons[^1]}."));
        else if (c.FindSprite(VassalCatalog.SpecialistSpritePrefix + levels.Icon) is null || c.FindSprite(VassalCatalog.SpecialistSpritePrefix + levels.Icon + "_large") is null)
            issues.Add(Error(field, $"The sprites of the {levels.Icon} icon are missing from the mod list."));
        foreach (var ethic in new[] { levels.LikedEthic, levels.DislikedEthic })
            if (ethic.Length > 0 && techs.FindEthic(ethic) is null) issues.Add(Error(field, $"Unknown ethic '{ethic}'."));
        if (levels.LikedEthic.Length > 0 && SameKey(levels.LikedEthic, levels.DislikedEthic))
            issues.Add(Error(field, "The liked and disliked ethic are the same."));

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var prefix = $"Level {Roman(i + 1)}: ";
            if (i > 0 && !(step.Years > 0 && step.Years <= MaxYears))
                issues.Add(Error(field, $"{prefix}the years must be above 0 and at most {MaxYears.ToString(CultureInfo.InvariantCulture)}."));
            BonusErrors(step.Subject, field, onceCounts: false, prefix, issues);
            BonusErrors(step.Overlord, field, onceCounts: false, prefix, issues);
            if (i > 0)
                RangeErrors(step.Contribution, groups, c, issues, prefix, checkDefault: false,
                    allows: g => (t.Contribution ?? []).Any(r => SameKey(r.Group, g)));
        }
    }

    // The keys the build makes for a custom type (see AddonBuilder): the conditions value for its bonuses, and for its levels the specialist
    // (also the specialist_type term value) and a perk for each level that has subject or overlord bonuses.
    static IEnumerable<(string Key, string Kind)> DerivedKeys(SubjectType t)
    {
        if (!t.Key.StartsWith(TypePrefix, StringComparison.Ordinal)) yield break;
        if ((t.SubjectBonuses?.Count ?? 0) + (t.OverlordBonuses?.Count ?? 0) > 0) yield return (ConditionsKey(t.Key), "conditions");
        if (t.Levels is not { } levels) yield break;
        yield return (SpecialistKey(t.Key), "specialist");
        var steps = levels.Steps ?? [];
        for (var i = 0; i < steps.Count; i++)
        {
            if ((steps[i].Subject?.Count ?? 0) > 0) yield return (PerkKey(t.Key, i + 1, overlord: false), "perk");
            if ((steps[i].Overlord?.Count ?? 0) > 0) yield return (PerkKey(t.Key, i + 1, overlord: true), "perk");
        }
    }

    // Those keys must be free in the mod list, and no other custom type makes them.
    static void DerivedKeyErrors(SubjectType t, int self, IReadOnlyList<SubjectType> types, VassalCatalog c, List<VassalIssue> issues)
    {
        const string field = "Key";
        foreach (var (key, kind) in DerivedKeys(t))
        {
            if (kind == "specialist" && c.FindSpecialist(key) is { } specialist)
                issues.Add(Error(field, $"{key} is already used by the specialist {specialist.Name} in the mod list."));
            if (kind != "perk" && c.FindTermValue(key) is { } value)
                issues.Add(Error(field, $"{key} is already used by the agreement term value {value.Name} in the mod list."));
            if (kind == "perk" && c.HasPerk(key))
                issues.Add(Error(field, $"{key} is already used by a specialist perk in the mod list."));
            if (Others(types.Count, self).Any(i => DerivedKeys(types[i]).Any(k => SameKey(k.Key, key))))
                issues.Add(Error(field, $"{key} is also made for another custom subject type."));
        }
    }

    // A term a custom type may set: a known term the negotiation screen shows, other than Contribution, with one of its own values that isn't
    // locked to another preset.
    static string? TermError(string term, string value, VassalCatalog c)
    {
        if (c.FindTerm(term) is not { } info) return $"Unknown term '{term}'.";
        if (info.Hidden) return $"{info.Name} is a hidden term, which Faz Addons sets itself.";
        if (info.IsResource) return $"{info.Name} is set with the contribution ranges, not as a term.";
        if (c.FindTermValue(value) is not { } v) return $"Unknown value '{value}' for {info.Name}.";
        if (!SameKey(v.Term ?? "", info.Key)) return $"{v.Name} ({v.Key}) is a value of {v.Term ?? "no term"}, not of {info.Name}.";
        if (v.Locked) return $"{v.Name} ({v.Key}) is only for the subject type its conditions name.";
        return null;
    }

    // Blocked values (any case; those that can't be blocked are ignored, with a warning) must leave agreements of the type its starting values
    // and at least one value of each term.
    static void BlockErrors(SubjectType t, VassalCatalog c, List<VassalIssue> issues)
    {
        var blocked = new HashSet<string>(t.Blocked ?? [], StringComparer.OrdinalIgnoreCase);
        if (blocked.Count == 0) return;
        const string field = nameof(SubjectType.Terms);
        foreach (var (term, value) in (t.Terms ?? new Dictionary<string, string>()).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (value is not null && TermError(term, value, c) is null && blocked.Contains(value))
                issues.Add(Error(field, $"{c.FindTerm(term)!.Name}: the starting value {c.FindTermValue(value)!.Name} is blocked."));
        foreach (var term in c.Terms.Where(x => !x.Hidden && !x.IsResource))
            if (term.Values.Where(v => IsBlockable(c, v.Key)).ToList() is { Count: > 0 } values && values.All(v => blocked.Contains(v.Key)))
                issues.Add(Error(field, $"{term.Name}: every value is blocked."));
    }

    static List<VassalIssue> TypeEditErrors(TypeEdit e, int self, IReadOnlyList<TypeEdit> edits, IReadOnlyList<ResourceGroup> groups, VassalCatalog c)
    {
        var issues = new List<VassalIssue>();
        if (c.FindPreset(e.Type) is null)
            issues.Add(Error(nameof(TypeEdit.Type), $"Unknown subject type '{e.Type}'."));
        else if (Others(edits.Count, self).Any(i => SameKey(edits[i].Type, e.Type)))
            issues.Add(Error(nameof(TypeEdit.Type), "The subject type is changed twice; only one change per type can be built."));
        RangeErrors(e.Contribution, groups, c, issues);
        LevelEditErrors(e, groups, c, issues);
        return issues;
    }

    // A game specialist's levels II and III, each once, of a level the specialist has.
    static void LevelEditErrors(TypeEdit e, IReadOnlyList<ResourceGroup> groups, VassalCatalog c, List<VassalIssue> issues)
    {
        const string field = nameof(TypeEdit.Levels);
        if (!SubjectRanges.HasLevelRanges(e.Levels) || c.FindPreset(e.Type) is not { } preset) return;
        if (preset.Specialist is not { } key || c.FindSpecialist(key) is not { } specialist)
        {
            issues.Add(Error(field, $"{preset.Name} has no specialist, so it has no levels."));
            return;
        }
        var seen = new HashSet<int>();
        foreach (var level in e.Levels!.Where(l => l.Contribution is { Count: > 0 }))
        {
            if (level.Level is not (2 or 3))
                issues.Add(Error(field, $"Level {level.Level} isn't 2 or 3, the levels that can have their own range."));
            else if (level.Level > specialist.LevelCount)
                issues.Add(Error(field, $"Level {level.Level} is above the {specialist.LevelCount} levels of {specialist.Key}."));
            else if (!seen.Add(level.Level))
                issues.Add(Error(field, $"Level {level.Level} is listed twice."));
            else
                RangeErrors(level.Contribution, groups, c, issues, $"Level {level.Level}: ", checkDefault: false);
        }
    }

    static List<VassalIssue> GroupErrors(ResourceGroup g, int self, IReadOnlyList<SubjectType> types, IReadOnlyList<ResourceGroup> groups, VassalCatalog c)
    {
        var issues = new List<VassalIssue>();
        KeyErrors(g.Key, GroupPrefix, Others(groups.Count, self).Any(i => SameKey(groups[i].Key, g.Key)), "Another custom resource group uses this key.", c, issues);
        if (string.IsNullOrWhiteSpace(g.Name)) issues.Add(Error(nameof(ResourceGroup.Name), "The name is empty."));
        ResourceErrors(g.Resources, c, issues);
        if (!double.IsFinite(g.Weight)) issues.Add(Error(nameof(ResourceGroup.Weight), "The value weight isn't a number."));
        if (!OnStep(g.BaseMin)) issues.Add(Error(nameof(ResourceGroup.BaseMin), "The minimum for types without their own range: " + StepRule));
        if (!OnStep(g.BaseMax)) issues.Add(Error(nameof(ResourceGroup.BaseMax), "The maximum for types without their own range: " + StepRule));
        if (OnStep(g.BaseMin) && OnStep(g.BaseMax) && g.BaseMin > g.BaseMax + Tolerance)
            issues.Add(Error(nameof(ResourceGroup.BaseMin), "For types without their own range, the minimum is above the maximum."));
        foreach (var p in g.ShownFor ?? [])
            if (c.FindPreset(p) is null && !(p.Length > 0 && types.Any(t => SameKey(t.Key, p))))
                issues.Add(Error(nameof(ResourceGroup.ShownFor), $"Unknown subject type '{p}'."));
        return issues;
    }

    static List<VassalIssue> GroupEditErrors(GroupEdit e, int self, IReadOnlyList<GroupEdit> edits, VassalCatalog c)
    {
        var issues = new List<VassalIssue>();
        if (c.FindGroup(e.Group) is null)
            issues.Add(Error(nameof(GroupEdit.Group), $"Unknown resource group '{e.Group}'."));
        else if (Others(edits.Count, self).Any(i => SameKey(edits[i].Group, e.Group)))
            issues.Add(Error(nameof(GroupEdit.Group), "The resource group is changed twice; only one change per group can be built."));
        ResourceErrors(e.Resources, c, issues);
        if (e.Weight is { } weight && !double.IsFinite(weight)) issues.Add(Error(nameof(GroupEdit.Weight), "The value weight isn't a number."));
        return issues;
    }

    static void KeyErrors(string key, string prefix, bool duplicate, string duplicateMessage, VassalCatalog c, List<VassalIssue> issues)
    {
        const string field = "Key";
        if (key.Length == 0)
        {
            issues.Add(Error(field, "The key is empty."));
            return;
        }
        if (!KeyPattern.IsMatch(key)) issues.Add(Error(field, "The key may only contain lower-case letters, digits and _."));
        if (!key.StartsWith(prefix, StringComparison.Ordinal)) issues.Add(Error(field, $"The key must start with {prefix}."));
        if (c.FindPreset(key) is { } preset) issues.Add(Error(field, $"The key is already used by the subject type {preset.Name} in the mod list."));
        if (c.FindTermValue(key) is { } value) issues.Add(Error(field, $"The key is already used by the agreement term value {value.Name} in the mod list."));
        if (duplicate) issues.Add(Error(field, duplicateMessage));
    }

    static void ResourceErrors(IReadOnlyList<string>? resources, VassalCatalog c, List<VassalIssue> issues)
    {
        foreach (var r in resources ?? [])
            if (!c.HasResource(r)) issues.Add(Error("Resources", $"Unknown resource '{r}'."));
    }

    // Each range's group must be a built-in or custom group, and its values multiples of 5% within the game's limits, ordered. A level's
    // ranges (prefix) have no default to check and only name groups the type allows (allows, when given).
    static void RangeErrors(IReadOnlyList<GroupRange>? ranges, IReadOnlyList<ResourceGroup> groups, VassalCatalog c, List<VassalIssue> issues,
        string prefix = "", bool checkDefault = true, Func<string, bool>? allows = null)
    {
        const string field = "Contribution";
        foreach (var r in ranges ?? [])
        {
            var name = GroupName(r.Group, groups, c);
            if (name is null)
                issues.Add(Error(field, $"{prefix}Unknown resource group '{r.Group}'.", r.Group));
            else if (!OnStep(r.Min) || !OnStep(r.Max) || (checkDefault && !OnStep(r.Default)))
                issues.Add(Error(field, $"{prefix}{name}: the {StepRule}", r.Group));
            else if (r.Min > r.Max + Tolerance)
                issues.Add(Error(field, $"{prefix}{name}: the minimum is above the maximum.", r.Group));
            else if (checkDefault && (r.Default < r.Min - Tolerance || r.Default > r.Max + Tolerance))
                issues.Add(Error(field, $"{prefix}{name}: the default is outside the range.", r.Group));
            else if (allows is not null && !allows(r.Group))
                issues.Add(Error(field, $"{prefix}{name} isn't one of the resource groups level I allows.", r.Group));
        }
    }

    // A range for a custom group needs that group built.
    static void LeftOutGroups(IReadOnlyList<GroupRange>? ranges, IReadOnlyList<ResourceGroup> groups, bool[] groupOk, VassalCatalog c, List<VassalIssue> issues,
        string prefix = "")
    {
        foreach (var r in ranges ?? [])
        {
            if (c.FindGroup(r.Group) is not null) continue;
            var custom = Enumerable.Range(0, groups.Count).Where(i => SameKey(groups[i].Key, r.Group)).ToList();
            if (custom.Count > 0 && !custom.Any(i => groupOk[i]))
                issues.Add(Error("Contribution", $"{prefix}The resource group {Label(groups[custom[0]])} ({r.Group}) isn't added itself: it has errors.", r.Group));
        }
    }

    // Who has a resource once the edits are made: a built-in group (Group -1; Edit is the change that sets its resources, or -1) or a custom
    // group. Original: the built-in group has the resource in the game.
    sealed record Owner(string Key, string Name, int Group, int Edit, bool Original);

    // A resource may be in one group only. Built-in groups as the game has them are nobody's error, nor is a resource two of them already
    // share; a custom group or a change taking a resource another group has is left out. That repeats until nothing changes, because a change
    // left out leaves its group's resources as they were, which can then clash with others.
    static void ResourceClashes(IReadOnlyList<ResourceGroup> groups, IReadOnlyList<GroupEdit> edits, List<List<VassalIssue>> groupIssues,
        List<List<VassalIssue>> editIssues, VassalCatalog c)
    {
        var groupOk = groupIssues.Select(NoErrors).ToArray();
        var editOk = editIssues.Select(NoErrors).ToArray();
        for (var changed = true; changed;)
        {
            changed = false;
            var owners = new Dictionary<string, List<Owner>>(StringComparer.OrdinalIgnoreCase);
            void Own(string resource, Owner owner)
            {
                if (!owners.TryGetValue(resource, out var list)) owners[resource] = list = [];
                list.Add(owner);
            }
            foreach (var g in c.Groups)
            {
                var edit = Enumerable.Range(0, edits.Count).FirstOrDefault(i => editOk[i] && edits[i].Resources is not null && SameKey(edits[i].Group, g.Key), -1);
                foreach (var r in (edit >= 0 ? edits[edit].Resources! : g.Resources).Distinct(StringComparer.OrdinalIgnoreCase))
                    Own(r, new Owner(g.Key, g.Name, -1, edit, g.Resources.Contains(r, StringComparer.OrdinalIgnoreCase)));
            }
            for (var i = 0; i < groups.Count; i++)
                if (groupOk[i])
                    foreach (var r in (groups[i].Resources ?? []).Distinct(StringComparer.OrdinalIgnoreCase))
                        Own(r, new Owner(groups[i].Key, Label(groups[i]), i, -1, false));

            var clashes = new List<(Owner Owner, string Message)>();
            foreach (var (resource, list) in owners)
            {
                if (list.Count < 2) continue;
                foreach (var o in list)
                {
                    if (o.Group < 0 && o.Edit < 0) continue;
                    var other = list.FirstOrDefault(x => !ReferenceEquals(x, o) && !(o.Original && x.Original));
                    if (other is null) continue;
                    var takenOut = other.Group < 0 && other.Edit < 0 && Enumerable.Range(0, edits.Count).Any(i =>
                        !editOk[i] && SameKey(edits[i].Group, other.Key) && edits[i].Resources is { } kept && !kept.Contains(resource, StringComparer.OrdinalIgnoreCase));
                    clashes.Add((o, $"{resource} is also in {other.Name}" + (takenOut ? ", as the change taking it out is left out." : ".")));
                }
            }
            foreach (var (o, message) in clashes)
            {
                if (o.Group >= 0)
                {
                    groupIssues[o.Group].Add(Error("Resources", message));
                    groupOk[o.Group] = false;
                }
                else
                {
                    editIssues[o.Edit].Add(Error("Resources", message));
                    editOk[o.Edit] = false;
                }
                changed = true;
            }
        }
    }

    static IEnumerable<VassalIssue> TypeWarnings(SubjectType t, IReadOnlyList<ResourceGroup> groups, VassalCatalog c, TechAddonCatalog techs)
    {
        if ((t.Contribution?.Count ?? 0) == 0)
            yield return Warning(nameof(SubjectType.Contribution), "The type allows no resource group, so its agreements have no contribution.");
        // The build skips what can't be blocked, and has nothing to exclude the type from without the game's value.
        foreach (var key in (t.Blocked ?? []).Where(k => !IsBlockable(c, k)).Distinct(StringComparer.OrdinalIgnoreCase))
            yield return Warning(nameof(SubjectType.Terms), $"{key} can't be blocked for custom types, so it's ignored.");
        foreach (var term in c.Terms.Where(x => !x.Hidden && !x.IsResource))
            if (term.Values.Any(v => IsBlockable(c, v.Key) && (t.Blocked ?? []).Any(k => SameKey(k, v.Key)))
                && !(t.Terms ?? new Dictionary<string, string>()).Any(kv => SameKey(kv.Key, term.Key) && !string.IsNullOrEmpty(kv.Value)))
                yield return Warning(nameof(SubjectType.Terms), $"{term.Name}: values are blocked but no starting value is set, so the game picks one.");
        if (t.FullDiplomaticWeight && (c.FindTermValue(DiplomaticWeightValue) is not { } weight || !SameKey(weight.Term ?? "", DiplomaticWeightTerm)))
            yield return Warning(nameof(SubjectType.FullDiplomaticWeight),
                $"The game's −50% diplomatic weight for subjects ({DiplomaticWeightValue}) isn't in the mod list, so the switch does nothing.");
        foreach (var w in BonusWarnings(t.SubjectBonuses, nameof(SubjectType.SubjectBonuses), "", techs)) yield return w;
        foreach (var w in BonusWarnings(t.OverlordBonuses, nameof(SubjectType.OverlordBonuses), "", techs)) yield return w;
        if (t.Levels is not { Steps: { Count: > 0 } steps }) yield break;

        for (var i = 0; i < steps.Count; i++)
        {
            foreach (var w in BonusWarnings(steps[i].Subject, nameof(SubjectType.Levels), $"Level {Roman(i + 1)}: ", techs)) yield return w;
            foreach (var w in BonusWarnings(steps[i].Overlord, nameof(SubjectType.Levels), $"Level {Roman(i + 1)}: ", techs)) yield return w;
        }
        if (steps.All(s => (s.Subject?.Count ?? 0) + (s.Overlord?.Count ?? 0) == 0))
            yield return Warning(nameof(SubjectType.Levels), "The levels have no bonuses, so they only change the Contribution ranges.");

        // A level I range of 0 to 0 doesn't allow the group at any level, so the later levels' ranges for it aren't built.
        for (var i = 1; i < steps.Count; i++)
            foreach (var r in steps[i].Contribution ?? [])
                if ((t.Contribution ?? []).FirstOrDefault(s => SameKey(s.Group, r.Group)) is { } start && SubjectRanges.IsNotAllowed(start))
                    yield return Warning(nameof(SubjectType.Contribution),
                        $"Level {Roman(i + 1)}: the range for {GroupName(r.Group, groups, c) ?? r.Group} is ignored because level I doesn't allow the group.", r.Group);

        // Agreements start at level I's value, whatever later levels allow.
        foreach (var start in t.Contribution ?? [])
            for (var level = 2; level <= Math.Min(steps.Count, MaxLevels); level++)
                if (SubjectRanges.At(t.Contribution, steps, start.Group, level) is { } range
                    && (start.Default < range.Min - Tolerance || start.Default > range.Max + Tolerance))
                    yield return Warning(nameof(SubjectType.Contribution),
                        $"At level {level} the starting value {Percent(start.Default)} is outside the allowed range.", start.Group);
    }

    // The warnings about modifiers, as for techs; the bonuses with errors have none.
    static IEnumerable<VassalIssue> BonusWarnings(IReadOnlyList<Bonus>? bonuses, string field, string prefix, TechAddonCatalog techs)
    {
        foreach (var b in bonuses ?? [])
            if (ModifierChecks.IsValidKey(b.Modifier))
                foreach (var message in ModifierChecks.Warnings(b.Modifier, b.Value, techs)) yield return Warning(field, prefix + message);
    }

    static string Percent(double fraction) => Math.Round(fraction * 100, 2).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    static string Roman(int level) => level switch { 1 => "I", 2 => "II", 3 => "III", _ => level.ToString(CultureInfo.InvariantCulture) };

    static IEnumerable<VassalIssue> TypeEditWarnings(TypeEdit e, VassalCatalog c)
    {
        if (c.FindPreset(e.Type) is null || SubjectRanges.HasLevelRanges(e.Levels)) yield break;
        foreach (var r in e.Contribution ?? [])
            if (c.FindGroup(r.Group) is { } g && g.RangeFor(e.Type).Tiered)
                yield return Warning(nameof(TypeEdit.Contribution),
                    $"{g.Name}: the game's range for this type depends on more, such as the specialist tier; your range applies at every specialist tier.", r.Group);
    }

    // Agreements start at the edit's level I value, whatever the later levels allow (the game's own range where the edit has no entry). Not
    // at a level where both the starting value and the range are the game's: the game's own data is that way (Bulwark starts at -30% with a
    // level II range of -75% to -45%), and the editor stores the game's values for the groups the user didn't touch.
    static IEnumerable<VassalIssue> TypeEditLevelWarnings(TypeEdit e, VassalCatalog c)
    {
        if (!SubjectRanges.HasLevelRanges(e.Levels) || c.FindPreset(e.Type) is not { Specialist: { } key } preset || c.FindSpecialist(key) is not { } specialist)
            yield break;
        foreach (var start in e.Contribution ?? [])
        {
            if (c.FindGroup(start.Group) is not { } group) continue;
            var gameStart = Math.Abs(start.Default - SubjectRanges.GameRange(preset, group).Default) < Tolerance;
            for (var level = 2; level <= Math.Min(specialist.LevelCount, MaxLevels); level++)
            {
                // The game's own range at a level the edit has no entry for is as written, which may be the higher end first.
                var range = SubjectRanges.AtEdit(e.Contribution, e.Levels, group, e.Type, level);
                if (start.Default >= Math.Min(range.Min, range.Max) - Tolerance && start.Default <= Math.Max(range.Min, range.Max) + Tolerance) continue;
                if (gameStart && SameEndsAnyOrder(range, SubjectRanges.GameRange(preset, group, level))) continue;
                yield return Warning(nameof(TypeEdit.Contribution), $"At level {level} the starting value {Percent(start.Default)} is outside the allowed range.", start.Group);
            }
        }
    }

    // The same ends whichever is written first (the groups and defaults don't count).
    static bool SameEndsAnyOrder(GroupRange a, GroupRange b) =>
        Math.Abs(Math.Min(a.Min, a.Max) - Math.Min(b.Min, b.Max)) < Tolerance && Math.Abs(Math.Max(a.Min, a.Max) - Math.Max(b.Min, b.Max)) < Tolerance;

    static IEnumerable<VassalIssue> GroupWarnings(IReadOnlyList<string>? resources, double? weight)
    {
        if (resources is { Count: 0 }) yield return Warning("Resources", "The group has no resources.");
        if (weight is <= 0) yield return Warning("Weight", "The value weight is 0 or less, so the group's contributions count for nothing (or against) in agreements.");
    }

    // A multiple of the game's step within its limits.
    static bool OnStep(double value)
    {
        if (!double.IsFinite(value) || value < VassalCatalog.MinContribution - Tolerance || value > VassalCatalog.MaxContribution + Tolerance) return false;
        var steps = value / VassalCatalog.ContributionStep;
        return Math.Abs(steps - Math.Round(steps)) < 1e-6;
    }

    static bool NoErrors(IReadOnlyList<VassalIssue> issues) => issues.All(i => i.Level != TechIssueLevel.Error);

    static List<T> Kept<T>(IReadOnlyList<T>? items, IReadOnlyList<IReadOnlyList<VassalIssue>> issues) =>
        (items ?? []).Where((_, i) => NoErrors(issues[i])).ToList();

    // The list with the item, and its index: found by reference, else by value, else added at the end.
    static (IReadOnlyList<T> All, int Index) With<T>(IReadOnlyList<T>? list, T item) where T : class
    {
        var all = list ?? [];
        for (var i = 0; i < all.Count; i++)
            if (ReferenceEquals(all[i], item)) return (all, i);
        for (var i = 0; i < all.Count; i++)
            if (EqualityComparer<T>.Default.Equals(all[i], item)) return (all, i);
        return ([.. all, item], all.Count);
    }

    static string Label(ResourceGroup g) => string.IsNullOrWhiteSpace(g.Name) ? g.Key : g.Name;

    // A built-in group's name, else a custom group's label; null for an unknown group.
    static string? GroupName(string key, IReadOnlyList<ResourceGroup> groups, VassalCatalog c) =>
        c.FindGroup(key)?.Name ?? groups.Where(g => SameKey(g.Key, key)).Select(Label).FirstOrDefault();

    static VassalIssue Error(string field, string message, string? group = null) => new(TechIssueLevel.Error, field, message, group);

    static VassalIssue Warning(string field, string message, string? group = null) => new(TechIssueLevel.Warning, field, message, group);

    static IEnumerable<int> Others(int count, int self) => Enumerable.Range(0, count).Where(i => i != self);

    static bool SameKey(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
