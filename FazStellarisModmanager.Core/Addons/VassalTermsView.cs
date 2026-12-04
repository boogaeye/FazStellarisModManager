using System.Globalization;
using FazStellarisModmanager.Core.Descriptors;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// A resource group as the Vassal Terms editor shows it: a built-in group (its resources after its change) or a custom one (its name, else
/// its key). <see cref="BaseMin"/> and <see cref="BaseMax"/> are what types without a range of their own get: a built-in group's are the
/// game's bases, but a custom type without an entry for a built-in group isn't allowed it. <see cref="OnlyFor"/> holds the presets it is
/// shown for (built-in: the presets its potential names when it is locked to them; custom: its Shown for), empty for all.
/// <see cref="Known"/> is false for a group a range names that neither the game nor the settings have.
/// </summary>
public sealed record VassalGroupRef(string Key, string Name, IReadOnlyList<string> Resources, bool Custom, double BaseMin, double BaseMax,
    IReadOnlyList<string> OnlyFor, bool Known = true)
{
    /// <summary>Agreements of <paramref name="type"/> show the group.</summary>
    public bool OfferedTo(string type) => OnlyFor.Count == 0 || OnlyFor.Contains(type, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// One row of a subject type's contribution: the group, the type's own range for it (<see cref="Entry"/>, null without one) and the range in
/// force (<see cref="Shown"/>: the entry, else what the type gets without one). <see cref="Game"/> is a built-in type's range in the game (null
/// for custom types); <see cref="Tiered"/>: the game's range also depends on other conditions. <see cref="Offered"/>: the group is shown for
/// the type at all.
/// </summary>
public sealed record ContributionRow(VassalGroupRef Group, GroupRange? Entry, GroupRange Shown, GroupRange? Game, bool Tiered, bool Offered)
{
    /// <summary>The range in force lets agreements use the group (anything but 0 to 0).</summary>
    public bool Allowed => !VassalTermsView.IsNotAllowed(Shown);
}

/// <summary>A visible discrete term a custom type sets, with the values it may use (not locked to a preset), in the game's order.</summary>
public sealed record TermChoice(AgreementTermInfo Term, IReadOnlyList<AgreementTermValueInfo> Values);

/// <summary>A choice of subject type for a list: its key, the label shown and whether it is a custom type.</summary>
public sealed record TypeChoice(string Key, string Label, bool Custom);

/// <summary>A resource the group editor can add: key, name (else the key), icon (null without one) and the other group it is in (null when free).</summary>
public sealed record ResourceChoice(string Key, string Name, string? IconUri, string? InGroup);

/// <summary>The range a custom group gives the types without one of their own, as its editor offers it.</summary>
public enum GroupBaseRange { NotAllowed, Full, Custom }

/// <summary>
/// Display and edit helpers for the Vassal Terms addon on the Addons tab. Pure: the page saves the edited settings through
/// <see cref="AddonService.Save"/>. Custom types and groups are edited by their index in the settings' lists, built-in ones by key. Ranges
/// are fractions on the game's 5% steps between -75% and 75% (see <see cref="Snap"/>).
/// </summary>
public static class VassalTermsView
{
    /// <summary>The name of a subject type made without one to copy.</summary>
    public const string NewTypeName = "New subject type";

    /// <summary>The name of a group made with "New resource group".</summary>
    public const string NewGroupName = "New resource group";

    /// <summary>What a copy's name starts with.</summary>
    public const string CopyPrefix = "Copy of ";

    /// <summary>The AI weights of a type when the one it copies has none.</summary>
    public const int DefaultWeight = 50;

    /// <summary>The most resources the picker shows.</summary>
    public const int MaxResults = 40;

    const string Minus = "−";
    const string TypeFallbackSlug = "subject_type";
    const string GroupFallbackSlug = "group";
    const double Tolerance = 1e-6;

    static readonly VassalTermsSettings None = new();

    // ---- Settings ----

    /// <summary>The settings' vassal terms (an empty, shared instance when unset).</summary>
    public static VassalTermsSettings Vassal(AddonSettings settings) => settings.VassalTerms ?? None;

    /// <summary>The settings' custom subject types (none when unset).</summary>
    public static IReadOnlyList<SubjectType> Types(AddonSettings settings) => settings.VassalTerms?.Types ?? [];

    /// <summary>The settings' custom resource groups (none when unset).</summary>
    public static IReadOnlyList<ResourceGroup> Groups(AddonSettings settings) => settings.VassalTerms?.Groups ?? [];

    /// <summary>A copy with the vassal terms edited (their defaults when unset).</summary>
    public static AddonSettings EditVassal(AddonSettings settings, Func<VassalTermsSettings, VassalTermsSettings> edit) =>
        settings with { VassalTerms = edit(settings.VassalTerms ?? new VassalTermsSettings()) };

    // ---- Keys ----

    /// <summary>The key generated for a type's name: preset_faz_ plus its slug (see <see cref="TechnologiesView.Slug"/>; preset_faz_subject_type without one).</summary>
    public static string TypeKeyFor(string name) => VassalValidator.TypePrefix + (TechnologiesView.Slug(name) is { Length: > 0 } slug ? slug : TypeFallbackSlug);

    /// <summary>The key generated for a group's name: resource_subsidies_faz_ plus its slug (resource_subsidies_faz_group without one).</summary>
    public static string GroupKeyFor(string name) => VassalValidator.GroupPrefix + (TechnologiesView.Slug(name) is { Length: > 0 } slug ? slug : GroupFallbackSlug);

    /// <summary>True while a type's key is the one generated for its name, possibly made unique (…_2, …_3): renaming then changes it too.</summary>
    public static bool IsAutoTypeKey(string key, string name) => IsAutoKey(key, TypeKeyFor(name));

    /// <summary>True while a group's key is the one generated for its name, possibly made unique: renaming then changes it too.</summary>
    public static bool IsAutoGroupKey(string key, string name) => IsAutoKey(key, GroupKeyFor(name));

    static bool IsAutoKey(string key, string generated)
    {
        if (key == generated) return true;
        if (!key.StartsWith(generated + "_", StringComparison.Ordinal)) return false;
        var number = key[(generated.Length + 1)..];
        return number.Length is > 0 and < 10 && number[0] != '0' && number.All(char.IsAsciiDigit) && int.Parse(number, CultureInfo.InvariantCulture) >= 2;
    }

    /// <summary>
    /// <paramref name="key"/>, else with _2, _3… added: the first that no preset or term value of <paramref name="catalog"/> and no other custom
    /// type or group uses (any case); the type at <paramref name="exceptType"/> and the group at <paramref name="exceptGroup"/> don't count.
    /// </summary>
    public static string UniqueKey(string key, VassalTermsSettings settings, VassalCatalog catalog, int exceptType = -1, int exceptGroup = -1)
    {
        var taken = (settings.Types ?? []).Where((_, i) => i != exceptType).Select(t => t.Key)
            .Concat((settings.Groups ?? []).Where((_, i) => i != exceptGroup).Select(g => g.Key))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Free(string k) => !taken.Contains(k) && catalog.FindPreset(k) is null && catalog.FindTermValue(k) is null;
        if (Free(key)) return key;
        for (var n = 2; ; n++)
        {
            var numbered = key + "_" + n.ToString(CultureInfo.InvariantCulture);
            if (Free(numbered)) return numbered;
        }
    }

    // ---- Custom subject types ----

    /// <summary>A copy with <paramref name="type"/> added last.</summary>
    public static AddonSettings AddType(AddonSettings settings, SubjectType type) =>
        EditVassal(settings, v => v with { Types = [.. v.Types ?? [], type] });

    /// <summary>A copy with the type at <paramref name="index"/> edited; the same settings when there is none.</summary>
    public static AddonSettings EditType(AddonSettings settings, int index, Func<SubjectType, SubjectType> edit)
    {
        var types = Types(settings);
        if (index < 0 || index >= types.Count) return settings;
        var list = types.ToList();
        list[index] = edit(list[index]);
        return EditVassal(settings, v => v with { Types = list });
    }

    /// <summary>
    /// A copy without the type at <paramref name="index"/> (none left gives null); the same settings when there is none. Its key leaves the
    /// custom groups' Shown for, except where it is the only one: such a group keeps it (and reports it), so it isn't shown for every type.
    /// </summary>
    public static AddonSettings RemoveType(AddonSettings settings, int index, VassalCatalog catalog)
    {
        var types = Types(settings);
        if (index < 0 || index >= types.Count) return settings;
        var key = types[index].Key;
        var list = types.Where((_, i) => i != index).ToList();
        var result = EditVassal(settings, v => v with { Types = list.Count == 0 ? null : list });
        if (!OwnsReferences(key, list.Select(t => t.Key), catalog.FindPreset(key) is not null)) return result;
        return EditVassal(result, v => v with
        {
            Groups = v.Groups?.Select(g => g.ShownFor is { Count: > 1 } shown && shown.Any(p => SameKey(p, key))
                ? g with { ShownFor = shown.Where(p => !SameKey(p, key)).ToList() }
                : g).ToList(),
        });
    }

    /// <summary>The type at <paramref name="index"/> renamed; a generated key (see <see cref="IsAutoTypeKey"/>) follows the name, a key edited by hand is kept.</summary>
    public static AddonSettings RenameType(AddonSettings settings, int index, string name, VassalCatalog catalog)
    {
        var types = Types(settings);
        if (index < 0 || index >= types.Count) return settings;
        var type = types[index];
        var renamed = EditType(settings, index, t => t with { Name = name });
        return IsAutoTypeKey(type.Key, type.Name)
            ? SetTypeKey(renamed, index, UniqueKey(TypeKeyFor(name), Vassal(renamed), catalog, exceptType: index), catalog)
            : renamed;
    }

    /// <summary>
    /// The type at <paramref name="index"/> with another key; the custom groups' Shown for follow it, unless another type keeps the old key or
    /// the old key is a preset of the game.
    /// </summary>
    public static AddonSettings SetTypeKey(AddonSettings settings, int index, string key, VassalCatalog catalog)
    {
        var types = Types(settings);
        if (index < 0 || index >= types.Count || types[index].Key == key) return settings;
        var old = types[index].Key;
        var result = EditType(settings, index, t => t with { Key = key });
        if (!OwnsReferences(old, Types(result).Select(t => t.Key), catalog.FindPreset(old) is not null)) return result;
        return EditVassal(result, v => v with
        {
            Groups = v.Groups?.Select(g => g.ShownFor is { } shown && shown.Any(p => SameKey(p, old))
                ? g with { ShownFor = shown.Select(p => SameKey(p, old) ? key : p).ToList() }
                : g).ToList(),
        });
    }

    // References to a key belong to the item that had it when no other item still has it and the game doesn't define it.
    static bool OwnsReferences(string key, IEnumerable<string> others, bool inGame) =>
        key.Length > 0 && !inGame && !others.Any(k => SameKey(k, key));

    /// <summary>The icon of a type made without one to copy: the first GFX_diplomacy_status_is_ sprite, else the first sprite ("" without sprites).</summary>
    public static string DefaultIcon(VassalCatalog catalog) =>
        catalog.Sprites.FirstOrDefault(s => s.Name.StartsWith(VassalCatalog.StatusSpritePrefix, StringComparison.OrdinalIgnoreCase))?.Name
        ?? catalog.Sprites.FirstOrDefault()?.Name ?? "";

    /// <summary>
    /// A new type copied from a built-in one (or, with null, a blank one named <see cref="NewTypeName"/>): named "Copy of …", with a unique
    /// generated key, its icon (else <see cref="DefaultIcon"/>), texts, visible terms (unknown, hidden and locked values left out), AI weights
    /// and whether the AI proposes it, its requirements, and its contribution in force (its change's range, else the game's) for every group a
    /// new type is shown (custom groups only when they can be built), with the defaults it starts at kept within each range. Groups it may not
    /// use (0 to 0) get no entry.
    /// </summary>
    public static SubjectType NewType(VassalTermsSettings settings, VassalCatalog catalog, PresetInfo? source, VassalCheck? check = null)
    {
        if (source is null)
            return new SubjectType(UniqueKey(TypeKeyFor(NewTypeName), settings, catalog), NewTypeName, "", "", DefaultIcon(catalog), "");

        var name = CopyPrefix + source.Name;
        var terms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var t in source.DiscreteTerms)
            if (catalog.FindTerm(t.Key) is { Hidden: false, IsResource: false } term && catalog.FindTermValue(t.Value) is { Locked: false } value
                && SameKey(value.Term ?? "", term.Key))
                terms[term.Key] = value.Key;

        check ??= VassalValidator.Check(settings, catalog, TechAddonCatalog.Empty); // only the groups' issues are used here, and they don't depend on techs
        var groups = settings.Groups ?? [];
        var buildable = groups.Where((_, i) => i < check.Groups.Count && check.Groups[i].All(x => x.Level != TechIssueLevel.Error))
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var contribution = new List<GroupRange>();
        foreach (var row in BuiltInRows(source, settings, catalog, check))
        {
            // A new type is never in a group's Shown for nor named by a locked group's potential.
            if (!row.Group.Known || (row.Group.Custom && !buildable.Contains(row.Group.Key)) || !row.Group.OfferedTo("") || IsNotAllowed(row.Shown)) continue;
            contribution.Add(row.Shown);
        }
        return new SubjectType(
            UniqueKey(TypeKeyFor(name), settings, catalog), name, source.Description, source.Flavor,
            source.Icon is { } icon && catalog.FindSprite(icon) is not null ? icon : DefaultIcon(catalog),
            source.Key,
            terms.Count == 0 ? null : terms,
            contribution.Count == 0 ? null : contribution,
            RequirementsFrom: source.Key,
            PlayersCanPick: true,
            AiProposes: source.AiProposes,
            OverlordWeight: source.OverlordWeight ?? DefaultWeight,
            SubjectWeight: source.SubjectWeight ?? DefaultWeight);
    }

    /// <summary>A copy of a custom type named "Copy of …" with a unique generated key, copied from it, and everything else the same.</summary>
    public static SubjectType CopyType(VassalTermsSettings settings, VassalCatalog catalog, SubjectType source)
    {
        var name = CopyPrefix + (source.Name.Trim().Length > 0 ? source.Name : source.Key);
        return source with
        {
            Key = UniqueKey(TypeKeyFor(name), settings, catalog),
            Name = name,
            CopiedFrom = source.Key,
            Terms = source.Terms is { Count: > 0 } terms ? new Dictionary<string, string>(terms) : null,
            Contribution = source.Contribution is { Count: > 0 } ranges ? ranges.ToList() : null,
        };
    }

    /// <summary>The type with a discrete term set to a value, or without the term for a null or empty value (no terms left gives null).</summary>
    public static SubjectType SetTerm(SubjectType type, string term, string? value)
    {
        var terms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in type.Terms ?? new Dictionary<string, string>())
            if (!SameKey(k, term)) terms[k] = v;
        if (!string.IsNullOrEmpty(value)) terms[term] = value;
        return type with { Terms = terms.Count == 0 ? null : terms };
    }

    /// <summary>The value a type sets for a term (any case), or null.</summary>
    public static string? TermValue(SubjectType type, string term) =>
        (type.Terms ?? new Dictionary<string, string>()).FirstOrDefault(kv => SameKey(kv.Key, term)).Value;

    /// <summary>The terms a custom type sets: visible discrete terms of the game (not Contribution), each with its values not locked to a preset.</summary>
    public static IReadOnlyList<TermChoice> TermChoices(VassalCatalog catalog) =>
        catalog.Terms
            .Where(t => !t.Hidden && !t.IsResource)
            .Select(t => new TermChoice(t, t.Values.Where(v => !v.Locked).ToList()))
            .ToList();

    // ---- Contribution ranges ----

    /// <summary>A fraction on the game's contribution steps: the nearest multiple of 5% between -75% and 75% (never -0).</summary>
    public static double Snap(double fraction)
    {
        if (!double.IsFinite(fraction)) return 0;
        var clamped = Math.Clamp(fraction, VassalCatalog.MinContribution, VassalCatalog.MaxContribution);
        var snapped = Math.Round(Math.Round(clamped / VassalCatalog.ContributionStep) * VassalCatalog.ContributionStep, 2);
        return snapped == 0 ? 0 : snapped;
    }

    /// <summary>A whole percentage as a fraction on the game's steps (see <see cref="Snap"/>).</summary>
    public static double FromPercent(double percent) => Snap(percent / 100);

    /// <summary>A fraction as a whole percentage, for inputs and sliders.</summary>
    public static int ToPercent(double fraction) => (int)Math.Round(fraction * 100);

    /// <summary>The range with another minimum (on the steps); a higher maximum moves up with it and the default stays within.</summary>
    public static GroupRange WithMin(GroupRange range, double min)
    {
        var low = Snap(min);
        var high = Math.Max(Snap(range.Max), low);
        return range with { Min = low, Max = high, Default = Math.Clamp(Snap(range.Default), low, high) };
    }

    /// <summary>The range with another maximum (on the steps); a lower minimum moves down with it and the default stays within.</summary>
    public static GroupRange WithMax(GroupRange range, double max)
    {
        var high = Snap(max);
        var low = Math.Min(Snap(range.Min), high);
        return range with { Min = low, Max = high, Default = Math.Clamp(Snap(range.Default), low, high) };
    }

    /// <summary>The range with another default (on the steps), kept within the range.</summary>
    public static GroupRange WithDefault(GroupRange range, double value)
    {
        var low = Math.Min(Snap(range.Min), Snap(range.Max));
        var high = Math.Max(Snap(range.Min), Snap(range.Max));
        return range with { Min = low, Max = high, Default = Math.Clamp(Snap(value), low, high) };
    }

    /// <summary>0 to 0: agreements can't use the group.</summary>
    public static bool IsNotAllowed(GroupRange range) => Math.Abs(range.Min) < Tolerance && Math.Abs(range.Max) < Tolerance;

    /// <summary>The same range and default at the game's precision.</summary>
    public static bool SameRange(GroupRange a, GroupRange b) =>
        SameKey(a.Group, b.Group) && Math.Abs(a.Min - b.Min) < Tolerance && Math.Abs(a.Max - b.Max) < Tolerance && Math.Abs(a.Default - b.Default) < Tolerance;

    /// <summary>The range a group gets for a type, from <paramref name="min"/> and <paramref name="max"/> (on the steps, ordered) with the default kept within.</summary>
    public static GroupRange Range(string group, double min, double max, double @default = 0)
    {
        var low = Snap(Math.Min(min, max));
        var high = Snap(Math.Max(min, max));
        return new GroupRange(group, low, high, Math.Clamp(Snap(@default), low, high));
    }

    /// <summary>A list's entry for a group (any case), or null.</summary>
    public static GroupRange? Entry(IReadOnlyList<GroupRange>? entries, string group) => entries?.FirstOrDefault(r => SameKey(r.Group, group));

    /// <summary>The list with the range's group set to it (replacing its entry, else added last).</summary>
    public static IReadOnlyList<GroupRange> SetEntry(IReadOnlyList<GroupRange>? entries, GroupRange range)
    {
        var list = (entries ?? []).ToList();
        var i = list.FindIndex(r => SameKey(r.Group, range.Group));
        if (i >= 0) list[i] = range;
        else list.Add(range);
        return list;
    }

    /// <summary>The list without the group's entries (null when none are left).</summary>
    public static IReadOnlyList<GroupRange>? RemoveEntry(IReadOnlyList<GroupRange>? entries, string group)
    {
        var list = (entries ?? []).Where(r => !SameKey(r.Group, group)).ToList();
        return list.Count == 0 ? null : list;
    }

    /// <summary>
    /// The groups a subject type's contribution lists: the game's, then the custom groups that can be built, then any other group the entries
    /// name (custom groups with errors and unknown ones), so they can be seen and taken out.
    /// </summary>
    public static IReadOnlyList<VassalGroupRef> GroupRefs(VassalTermsSettings settings, VassalCatalog catalog, IReadOnlyList<GroupRange>? entries = null,
        VassalCheck? check = null)
    {
        check ??= VassalValidator.Check(settings, catalog, TechAddonCatalog.Empty); // only the groups' issues are used here, and they don't depend on techs
        var refs = catalog.Groups.Select(g => BuiltInRef(g, settings)).ToList();
        var groups = settings.Groups ?? [];
        for (var i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            var ok = i < check.Groups.Count && check.Groups[i].All(x => x.Level != TechIssueLevel.Error);
            if ((ok || Entry(entries, g.Key) is not null) && !refs.Any(r => SameKey(r.Key, g.Key))) refs.Add(CustomRef(g));
        }
        foreach (var e in entries ?? [])
            if (!refs.Any(r => SameKey(r.Key, e.Group))) refs.Add(new VassalGroupRef(e.Group, e.Group, [], Custom: true, 0, 0, [], Known: false));
        return refs;
    }

    static VassalGroupRef BuiltInRef(ResourceGroupInfo g, VassalTermsSettings settings) =>
        new(g.Key, g.Name, ResourcesOf(g, settings), Custom: false, g.BaseMin, g.BaseMax, LockedTo(g));

    static VassalGroupRef CustomRef(ResourceGroup g) =>
        new(g.Key, GroupLabel(g), g.Resources ?? [], Custom: true, g.BaseMin, g.BaseMax, g.ShownFor ?? []);

    /// <summary>
    /// A custom type's contribution rows (see <see cref="GroupRefs"/>): its entry, else the group's base for a custom group, else not allowed.
    /// </summary>
    public static IReadOnlyList<ContributionRow> CustomRows(SubjectType type, VassalTermsSettings settings, VassalCatalog catalog, VassalCheck? check = null) =>
        GroupRefs(settings, catalog, type.Contribution, check)
            .Select(g =>
            {
                var entry = Entry(type.Contribution, g.Key);
                return new ContributionRow(g, entry, entry ?? WithoutEntry(g), null, false, g.OfferedTo(type.Key));
            })
            .ToList();

    // What a custom type without an entry gets: a custom group's base, a built-in group not at all.
    static GroupRange WithoutEntry(VassalGroupRef g) => g.Custom && g.Known ? Range(g.Key, g.BaseMin, g.BaseMax) : new GroupRange(g.Key, 0, 0);

    /// <summary>
    /// A built-in type's contribution rows: the game's groups and the custom groups that can be built, each with the type's change's entry and
    /// its range in the game (a custom group's base), whose default is the contribution the type starts at.
    /// </summary>
    public static IReadOnlyList<ContributionRow> BuiltInRows(PresetInfo preset, VassalTermsSettings settings, VassalCatalog catalog, VassalCheck? check = null)
    {
        var edit = TypeEditOf(settings, preset.Key);
        return GroupRefs(settings, catalog, edit?.Contribution, check)
            .Select(g =>
            {
                var entry = Entry(edit?.Contribution, g.Key);
                var (game, tiered) = GameRange(preset, g, catalog);
                return new ContributionRow(g, entry, entry ?? game, game, tiered, g.OfferedTo(preset.Key));
            })
            .ToList();
    }

    // A built-in type's range in a group in the game, on the steps, with the default it starts at kept within; a custom group's base.
    static (GroupRange Range, bool Tiered) GameRange(PresetInfo preset, VassalGroupRef g, VassalCatalog catalog)
    {
        var start = preset.ResourceTerms.LastOrDefault(t => SameKey(t.Group, g.Key))?.Value ?? 0;
        if (g.Custom || catalog.FindGroup(g.Key) is not { } info) return (Range(g.Key, g.BaseMin, g.BaseMax, start), false);
        var range = info.RangeFor(preset.Key);
        return (Range(g.Key, range.Min, range.Max, start), range.Tiered);
    }

    /// <summary>
    /// The custom type allowed a group or not. Allowed: the type gets the full range, starting at 0. Not allowed: its entry goes, except for a
    /// custom group whose base allows it, where it gets 0 to 0.
    /// </summary>
    public static SubjectType SetAllowed(SubjectType type, VassalGroupRef group, bool allowed)
    {
        if (allowed) return type with { Contribution = SetEntry(type.Contribution, Range(group.Key, VassalCatalog.MinContribution, VassalCatalog.MaxContribution)) };
        var without = RemoveEntry(type.Contribution, group.Key);
        return group.Custom && group.Known && !IsNotAllowed(Range(group.Key, group.BaseMin, group.BaseMax))
            ? type with { Contribution = SetEntry(without, new GroupRange(group.Key, 0, 0)) }
            : type with { Contribution = without };
    }

    /// <summary>The custom type's range for a group edited, starting from the one in force (see <see cref="CustomRows"/>).</summary>
    public static SubjectType EditRange(SubjectType type, VassalGroupRef group, Func<GroupRange, GroupRange> edit) =>
        type with { Contribution = SetEntry(type.Contribution, edit(Entry(type.Contribution, group.Key) ?? WithoutEntry(group)) with { Group = group.Key }) };

    // ---- Built-in subject types ----

    /// <summary>The change of a built-in type (any case), or null.</summary>
    public static TypeEdit? TypeEditOf(VassalTermsSettings settings, string preset) => settings.BaseTypeEdits?.FirstOrDefault(e => SameKey(e.Type, preset));

    /// <summary>
    /// The built-in type's range for a group edited, starting from the one in force. A range equal to the game's (with its default) drops the
    /// entry; the change is made when missing and dropped when no entry is left.
    /// </summary>
    public static AddonSettings EditTypeRange(AddonSettings settings, VassalCatalog catalog, string preset, string group, Func<GroupRange, GroupRange> edit)
    {
        if (catalog.FindPreset(preset) is not { } info) return settings;
        var row = BuiltInRows(info, Vassal(settings), catalog).FirstOrDefault(r => SameKey(r.Group.Key, group));
        if (row is null) return settings;
        var range = edit(row.Shown) with { Group = row.Group.Key };
        return row.Game is { } game && SameRange(range, game)
            ? ResetTypeRange(settings, preset, group)
            : SetTypeEntries(settings, preset, e => SetEntry(e, range));
    }

    /// <summary>The built-in type back to the game's range for a group: its change's entry goes, and the change with its last one.</summary>
    public static AddonSettings ResetTypeRange(AddonSettings settings, string preset, string group) =>
        TypeEditOf(Vassal(settings), preset) is null ? settings : SetTypeEntries(settings, preset, e => RemoveEntry(e, group) ?? []);

    static AddonSettings SetTypeEntries(AddonSettings settings, string preset, Func<IReadOnlyList<GroupRange>, IReadOnlyList<GroupRange>> edit) =>
        EditVassal(settings, v =>
        {
            var edits = (v.BaseTypeEdits ?? []).ToList();
            var i = edits.FindIndex(e => SameKey(e.Type, preset));
            var entries = edit(i >= 0 ? edits[i].Contribution ?? [] : []);
            if (entries.Count == 0)
            {
                if (i >= 0) edits.RemoveAt(i);
            }
            else if (i >= 0) edits[i] = edits[i] with { Contribution = entries };
            else edits.Add(new TypeEdit(preset, entries));
            return v with { BaseTypeEdits = edits.Count == 0 ? null : edits };
        });

    // ---- Resource groups ----

    /// <summary>A built-in group's resources once its change is made (its change's list, else the game's).</summary>
    public static IReadOnlyList<string> ResourcesOf(ResourceGroupInfo group, VassalTermsSettings settings) => GroupEditOf(settings, group.Key)?.Resources ?? group.Resources;

    /// <summary>The change of a built-in group (any case), or null.</summary>
    public static GroupEdit? GroupEditOf(VassalTermsSettings settings, string group) => settings.BaseGroupEdits?.FirstOrDefault(e => SameKey(e.Group, group));

    /// <summary>The presets a locked built-in group is shown for: those its potential names outside NOT and NOR (none when it isn't locked).</summary>
    public static IReadOnlyList<string> LockedTo(ResourceGroupInfo group)
    {
        if (!group.Locked || Parse(group.PotentialText) is not { } potential) return [];
        var presets = new List<string>();
        Collect(potential);
        return presets.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        void Collect(PdxBlock b)
        {
            foreach (var e in b.Entries)
            {
                if (e.Value is string s && e.Key.Equals("agreement_preset", StringComparison.OrdinalIgnoreCase)) presets.Add(s);
                else if (e.Value is PdxBlock inner && !e.Key.Equals("NOT", StringComparison.OrdinalIgnoreCase) && !e.Key.Equals("NOR", StringComparison.OrdinalIgnoreCase))
                    Collect(inner);
            }
            foreach (var inner in b.Items.OfType<PdxBlock>()) Collect(inner);
        }
    }

    // A potential's text parsed (the parser is lenient); null without one.
    static PdxBlock? Parse(string? text) => string.IsNullOrWhiteSpace(text) ? null : ParadoxScriptParser.Parse(text);

    /// <summary>
    /// The group a resource is in once every change is made: the game's groups (with their changes' resources), then the custom ones, without
    /// <paramref name="except"/> (a group key); null when none has it.
    /// </summary>
    public static string? GroupOf(string resource, VassalTermsSettings settings, VassalCatalog catalog, string? except = null)
    {
        foreach (var g in catalog.Groups)
            if (!SameKey(g.Key, except ?? "") && ResourcesOf(g, settings).Contains(resource, StringComparer.OrdinalIgnoreCase)) return g.Name;
        foreach (var g in settings.Groups ?? [])
            if (!SameKey(g.Key, except ?? "") && (g.Resources ?? []).Contains(resource, StringComparer.OrdinalIgnoreCase)) return GroupLabel(g);
        return null;
    }

    /// <summary>
    /// The resources the picker of a group (<paramref name="group"/>, its key, holding <paramref name="current"/>) offers: the strategic
    /// resources of the list whose key or name holds every word of the search (all for an empty one) and that the group doesn't have, free ones
    /// first, each with the other group it is in; at most <paramref name="max"/>. Names and icons come from <paramref name="market"/>.
    /// </summary>
    public static SearchResult<ResourceChoice> SearchResources(VassalTermsSettings settings, VassalCatalog catalog, MarketCatalog? market, string group,
        IReadOnlyList<string> current, string? search, int max = MaxResults)
    {
        var words = (search ?? "").Split([' ', '_'], StringSplitOptions.RemoveEmptyEntries);
        var matches = catalog.Resources
            .Where(r => !current.Contains(r, StringComparer.OrdinalIgnoreCase))
            .Select(r => market?.Find(r) is { } info
                ? new ResourceChoice(r, info.Name, info.IconUri, GroupOf(r, settings, catalog, group))
                : new ResourceChoice(r, r, null, GroupOf(r, settings, catalog, group)))
            .Where(c => words.All(w => c.Key.Contains(w, StringComparison.OrdinalIgnoreCase) || c.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.InGroup is null ? 0 : 1)
            .ToList();
        return new SearchResult<ResourceChoice>(matches.Take(max).ToList(), matches.Count);
    }

    /// <summary>A built-in group with a resource added last; nothing changes when it has it.</summary>
    public static AddonSettings AddBuiltInResource(AddonSettings settings, VassalCatalog catalog, string group, string resource) =>
        catalog.FindGroup(group) is { } info && !ResourcesOf(info, Vassal(settings)).Contains(resource, StringComparer.OrdinalIgnoreCase)
            ? EditGroupEdit(settings, info, e => e with { Resources = [.. ResourcesOf(info, Vassal(settings)), resource] })
            : settings;

    /// <summary>A built-in group without a resource.</summary>
    public static AddonSettings RemoveBuiltInResource(AddonSettings settings, VassalCatalog catalog, string group, string resource) =>
        catalog.FindGroup(group) is { } info
            ? EditGroupEdit(settings, info, e => e with { Resources = ResourcesOf(info, Vassal(settings)).Where(r => !SameKey(r, resource)).ToList() })
            : settings;

    /// <summary>A built-in group with another value weight.</summary>
    public static AddonSettings SetBuiltInWeight(AddonSettings settings, VassalCatalog catalog, string group, double weight) =>
        catalog.FindGroup(group) is { } info ? EditGroupEdit(settings, info, e => e with { Weight = weight }) : settings;

    /// <summary>A built-in group back to the game's resources and weight: its change goes.</summary>
    public static AddonSettings ResetGroupEdit(AddonSettings settings, string group) =>
        GroupEditOf(Vassal(settings), group) is null
            ? settings
            : EditVassal(settings, v => v with { BaseGroupEdits = (v.BaseGroupEdits ?? []).Where(e => !SameKey(e.Group, group)).ToList() is { Count: > 0 } left ? left : null });

    // A built-in group's change edited (made when missing). Resources the game's group has (in any order) and a weight equal to the game's
    // change nothing, so they are dropped, and the change with them when nothing is left.
    static AddonSettings EditGroupEdit(AddonSettings settings, ResourceGroupInfo info, Func<GroupEdit, GroupEdit> edit) =>
        EditVassal(settings, v =>
        {
            var edits = (v.BaseGroupEdits ?? []).ToList();
            var i = edits.FindIndex(e => SameKey(e.Group, info.Key));
            var changed = edit(i >= 0 ? edits[i] : new GroupEdit(info.Key));
            if (changed.Resources is { } resources && resources.Count == info.Resources.Count
                && resources.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(info.Resources))
                changed = changed with { Resources = null };
            if (changed.Weight is { } weight && info.Weight is { } game && Math.Round(weight, 4) == Math.Round(game, 4))
                changed = changed with { Weight = null };
            var empty = changed.Resources is null && changed.Weight is null;
            if (i >= 0)
            {
                if (empty) edits.RemoveAt(i);
                else edits[i] = changed;
            }
            else if (!empty) edits.Add(changed);
            return v with { BaseGroupEdits = edits.Count == 0 ? null : edits };
        });

    /// <summary>A new custom group named <see cref="NewGroupName"/> with a unique generated key: no resources, weight 1, not allowed for types without a range.</summary>
    public static ResourceGroup NewGroup(VassalTermsSettings settings, VassalCatalog catalog) =>
        new(UniqueKey(GroupKeyFor(NewGroupName), settings, catalog), NewGroupName, []);

    /// <summary>A copy with <paramref name="group"/> added last.</summary>
    public static AddonSettings AddGroup(AddonSettings settings, ResourceGroup group) =>
        EditVassal(settings, v => v with { Groups = [.. v.Groups ?? [], group] });

    /// <summary>A copy with the custom group at <paramref name="index"/> edited; the same settings when there is none.</summary>
    public static AddonSettings EditGroup(AddonSettings settings, int index, Func<ResourceGroup, ResourceGroup> edit)
    {
        var groups = Groups(settings);
        if (index < 0 || index >= groups.Count) return settings;
        var list = groups.ToList();
        list[index] = edit(list[index]);
        return EditVassal(settings, v => v with { Groups = list });
    }

    /// <summary>
    /// A copy without the custom group at <paramref name="index"/> (none left gives null); the same settings when there is none. The types'
    /// ranges for it go too (a built-in type's change with its last one), unless another group keeps its key.
    /// </summary>
    public static AddonSettings RemoveGroup(AddonSettings settings, int index, VassalCatalog catalog)
    {
        var groups = Groups(settings);
        if (index < 0 || index >= groups.Count) return settings;
        var key = groups[index].Key;
        var list = groups.Where((_, i) => i != index).ToList();
        var result = EditVassal(settings, v => v with { Groups = list.Count == 0 ? null : list });
        if (!OwnsReferences(key, list.Select(g => g.Key), catalog.FindGroup(key) is not null)) return result;
        return EditVassal(result, v =>
        {
            var edits = (v.BaseTypeEdits ?? []).Select(e => e with { Contribution = RemoveEntry(e.Contribution, key) ?? [] }).Where(e => e.Contribution.Count > 0).ToList();
            return v with
            {
                Types = v.Types?.Select(t => Entry(t.Contribution, key) is null ? t : t with { Contribution = RemoveEntry(t.Contribution, key) }).ToList(),
                BaseTypeEdits = edits.Count == 0 ? null : edits,
            };
        });
    }

    /// <summary>The custom group at <paramref name="index"/> renamed; a generated key (see <see cref="IsAutoGroupKey"/>) follows the name.</summary>
    public static AddonSettings RenameGroup(AddonSettings settings, int index, string name, VassalCatalog catalog)
    {
        var groups = Groups(settings);
        if (index < 0 || index >= groups.Count) return settings;
        var group = groups[index];
        var renamed = EditGroup(settings, index, g => g with { Name = name });
        return IsAutoGroupKey(group.Key, group.Name)
            ? SetGroupKey(renamed, index, UniqueKey(GroupKeyFor(name), Vassal(renamed), catalog, exceptGroup: index), catalog)
            : renamed;
    }

    /// <summary>
    /// The custom group at <paramref name="index"/> with another key; the types' ranges for it follow, unless another group keeps the old key or
    /// the old key is a group of the game.
    /// </summary>
    public static AddonSettings SetGroupKey(AddonSettings settings, int index, string key, VassalCatalog catalog)
    {
        var groups = Groups(settings);
        if (index < 0 || index >= groups.Count || groups[index].Key == key) return settings;
        var old = groups[index].Key;
        var result = EditGroup(settings, index, g => g with { Key = key });
        if (!OwnsReferences(old, Groups(result).Select(g => g.Key), catalog.FindGroup(old) is not null)) return result;
        IReadOnlyList<GroupRange>? Follow(IReadOnlyList<GroupRange>? entries) =>
            entries?.Select(r => SameKey(r.Group, old) ? r with { Group = key } : r).ToList();
        return EditVassal(result, v => v with
        {
            Types = v.Types?.Select(t => Entry(t.Contribution, old) is null ? t : t with { Contribution = Follow(t.Contribution) }).ToList(),
            BaseTypeEdits = v.BaseTypeEdits?.Select(e => Entry(e.Contribution, old) is null ? e : e with { Contribution = Follow(e.Contribution)! }).ToList(),
        });
    }

    /// <summary>The group with a resource added last; the same group when it has it (any case).</summary>
    public static ResourceGroup AddResource(ResourceGroup group, string resource) =>
        (group.Resources ?? []).Contains(resource, StringComparer.OrdinalIgnoreCase) ? group : group with { Resources = [.. group.Resources ?? [], resource] };

    /// <summary>The group without a resource.</summary>
    public static ResourceGroup RemoveResource(ResourceGroup group, string resource) =>
        group with { Resources = (group.Resources ?? []).Where(r => !SameKey(r, resource)).ToList() };

    /// <summary>The group shown for one more type; the same group when it is already.</summary>
    public static ResourceGroup AddShownFor(ResourceGroup group, string type) =>
        (group.ShownFor ?? []).Contains(type, StringComparer.OrdinalIgnoreCase) ? group : group with { ShownFor = [.. group.ShownFor ?? [], type] };

    /// <summary>The group no longer shown for a type (none left gives null: shown for all).</summary>
    public static ResourceGroup RemoveShownFor(ResourceGroup group, string type)
    {
        var list = (group.ShownFor ?? []).Where(p => !SameKey(p, type)).ToList();
        return group with { ShownFor = list.Count == 0 ? null : list };
    }

    /// <summary>What a custom group's range for types without one is: not allowed (0 to 0), the full range, or another.</summary>
    public static GroupBaseRange BaseRange(ResourceGroup group) =>
        Math.Abs(group.BaseMin) < Tolerance && Math.Abs(group.BaseMax) < Tolerance ? GroupBaseRange.NotAllowed
        : Math.Abs(group.BaseMin - VassalCatalog.MinContribution) < Tolerance && Math.Abs(group.BaseMax - VassalCatalog.MaxContribution) < Tolerance ? GroupBaseRange.Full
        : GroupBaseRange.Custom;

    /// <summary>The group with the range for types without one set: 0 to 0, the full range, or (custom) the range it has, kept on the steps and ordered.</summary>
    public static ResourceGroup WithBaseRange(ResourceGroup group, GroupBaseRange range) => range switch
    {
        GroupBaseRange.NotAllowed => group with { BaseMin = 0, BaseMax = 0 },
        GroupBaseRange.Full => group with { BaseMin = VassalCatalog.MinContribution, BaseMax = VassalCatalog.MaxContribution },
        _ => WithBase(group, group.BaseMin, group.BaseMax),
    };

    /// <summary>The group with the range for types without one set from two fractions (on the steps; the minimum moves the maximum up and the other way round).</summary>
    public static ResourceGroup WithBase(ResourceGroup group, double min, double max) =>
        group with { BaseMin = Snap(Math.Min(min, max)), BaseMax = Snap(Math.Max(min, max)) };

    /// <summary>The types a custom group can be shown for and isn't yet: the game's shown types, then the custom types (keys the game has left out).</summary>
    public static IReadOnlyList<TypeChoice> ShownForChoices(ResourceGroup group, VassalTermsSettings settings, VassalCatalog catalog)
    {
        var chosen = new HashSet<string>(group.ShownFor ?? [], StringComparer.OrdinalIgnoreCase);
        return catalog.Presets.Where(p => p.Shown).Select(p => new TypeChoice(p.Key, PresetLabel(p, catalog), Custom: false))
            .Concat((settings.Types ?? []).Where(t => t.Key.Length > 0 && catalog.FindPreset(t.Key) is null).Select(t => new TypeChoice(t.Key, TypeName(t), Custom: true)))
            .Where(c => !chosen.Contains(c.Key))
            .DistinctBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The requirements a custom type can copy: "Same as …" each shown type of the game, the current one when it is another preset (or unknown),
    /// and "Anyone" (""), last.
    /// </summary>
    public static IReadOnlyList<TypeChoice> RequirementChoices(string current, VassalCatalog catalog)
    {
        var list = catalog.Presets.Where(p => p.Shown).Select(p => new TypeChoice(p.Key, "Same as " + PresetLabel(p, catalog), Custom: false)).ToList();
        if (current.Length > 0 && !list.Any(c => SameKey(c.Key, current)))
            list.Add(catalog.FindPreset(current) is { } p
                ? new TypeChoice(p.Key, "Same as " + p.Name + " (" + p.Key + ")", Custom: false)
                : new TypeChoice(current, "Unknown: " + current, Custom: false));
        list.Add(new TypeChoice("", "Anyone", Custom: false));
        return list;
    }

    // ---- Display ----

    /// <summary>A preset's name, with its key added when another shown preset has the same name (the game has two Satrapies).</summary>
    public static string PresetLabel(PresetInfo preset, VassalCatalog catalog) =>
        catalog.Presets.Any(p => p.Shown && !SameKey(p.Key, preset.Key) && string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase))
            ? preset.Name + " (" + preset.Key + ")"
            : preset.Name;

    /// <summary>A custom type's name, else its key, else "(no name)".</summary>
    public static string TypeName(SubjectType type) => type.Name.Trim().Length > 0 ? type.Name : type.Key.Length > 0 ? type.Key : "(no name)";

    /// <summary>A custom group's name, else its key.</summary>
    public static string GroupLabel(ResourceGroup group) => group.Name.Trim().Length > 0 ? group.Name : group.Key;

    /// <summary>A subject type by key: a custom type's name, else a preset's name, else the key.</summary>
    public static string TypeLabel(string key, VassalTermsSettings settings, VassalCatalog catalog) =>
        (settings.Types ?? []).FirstOrDefault(t => SameKey(t.Key, key)) is { } custom ? TypeName(custom)
        : catalog.FindPreset(key)?.Name ?? key;

    /// <summary>A built-in type's line in the list: "base game" (else the mod it comes from), plus "specialist" and "megacorps" where they apply.</summary>
    public static string PresetNote(PresetInfo preset)
    {
        var parts = new List<string> { preset.SourceName is "Base game" ? "base game" : preset.SourceName };
        if (preset.SpecialistType is not null) parts.Add("specialist");
        if (MegacorpsOnly(preset)) parts.Add("megacorps");
        return string.Join(" · ", parts);
    }

    /// <summary>A custom type's line in the list: "custom · from Tributary" (the type it was copied from), else "custom".</summary>
    public static string CustomNote(SubjectType type, VassalTermsSettings settings, VassalCatalog catalog) =>
        type.CopiedFrom.Length == 0 ? "custom" : "custom · from " + TypeLabel(type.CopiedFrom, settings, catalog);

    /// <summary>
    /// A built-in group's line: "base game" (else its mod), plus "… only" when it is locked to presets (by their names). Custom groups say "custom".
    /// </summary>
    public static string GroupNote(ResourceGroupInfo group, VassalCatalog catalog)
    {
        var note = group.SourceName is "Base game" ? "base game" : group.SourceName;
        var only = LockedTo(group);
        return only.Count == 0 ? note : note + " · " + string.Join(", ", only.Select(p => catalog.FindPreset(p)?.Name ?? p)) + " only";
    }

    /// <summary>Who a group is limited to, by name ("Planetary Purgers"); empty when it is shown for all.</summary>
    public static string OnlyForText(VassalGroupRef group, VassalTermsSettings settings, VassalCatalog catalog) =>
        string.Join(", ", group.OnlyFor.Select(p => TypeLabel(p, settings, catalog)));

    /// <summary>
    /// The preset's requirements need the other party to be a megacorp: its potential has "is_megacorp = yes" outside NOT, NOR, OR, NAND,
    /// iterators and if blocks.
    /// </summary>
    public static bool MegacorpsOnly(PresetInfo preset)
    {
        if (preset.PotentialText?.Contains("is_megacorp", StringComparison.OrdinalIgnoreCase) != true || Parse(preset.PotentialText) is not { } block) return false;
        return Requires(block);

        static bool Requires(PdxBlock b)
        {
            foreach (var e in b.Entries)
            {
                if (e.Value is string s)
                {
                    if (e.Key.Equals("is_megacorp", StringComparison.OrdinalIgnoreCase) && s.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
                    continue;
                }
                if (e.Value is not PdxBlock inner) continue;
                var key = e.Key.ToLowerInvariant();
                if (key is "not" or "nor" or "or" or "nand" or "if" or "else" or "else_if" || key.StartsWith("any_", StringComparison.Ordinal)
                    || key.StartsWith("count_", StringComparison.Ordinal) || key.StartsWith("calc_", StringComparison.Ordinal)) continue;
                if (Requires(inner)) return true;
            }
            return false;
        }
    }

    /// <summary>The Vassal Terms line in the addon list: "2 types · 1 group · 3 changes" (only the parts there are), else "No changes".</summary>
    public static string Summary(VassalTermsSettings? settings)
    {
        var parts = new List<string>();
        if (settings?.Types?.Count is > 0 and var types) parts.Add(Count(types, "type"));
        if (settings?.Groups?.Count is > 0 and var groups) parts.Add(Count(groups, "group"));
        if ((settings?.BaseTypeEdits?.Count ?? 0) + (settings?.BaseGroupEdits?.Count ?? 0) is > 0 and var changes) parts.Add(Count(changes, "change"));
        return parts.Count == 0 ? "No changes" : string.Join(" · ", parts);
    }

    static string Count(int n, string noun) => n.ToString(CultureInfo.InvariantCulture) + " " + noun + (n == 1 ? "" : "s");

    /// <summary>A contribution as the game shows it: "+30%", "−45%" or "0%".</summary>
    public static string Percent(double fraction)
    {
        var percent = ToPercent(fraction);
        return percent == 0 ? "0%" : (percent > 0 ? "+" : Minus) + Math.Abs(percent).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>"+15% … +60%", or "not allowed" for 0 to 0.</summary>
    public static string RangeText(GroupRange range) => IsNotAllowed(range) ? "not allowed" : Percent(range.Min) + " … " + Percent(range.Max);

    /// <summary>Where a fraction sits on the −75% … +75% bar, from 0 to 1.</summary>
    public static double BarPosition(double fraction) =>
        Math.Clamp((fraction - VassalCatalog.MinContribution) / (VassalCatalog.MaxContribution - VassalCatalog.MinContribution), 0, 1);

    /// <summary>The badge of a type or group: red (Error) with errors, yellow (Warning) with only warnings, none without issues.</summary>
    public static TechIssueLevel? Badge(IReadOnlyList<VassalIssue> issues) =>
        issues.Any(i => i.Level == TechIssueLevel.Error) ? TechIssueLevel.Error
        : issues.Count > 0 ? TechIssueLevel.Warning
        : null;

    /// <summary>A value weight for an input: invariant, up to 4 decimals, never "-0".</summary>
    public static string Number(double value)
    {
        var rounded = Math.Round(value, 4);
        return (rounded == 0 ? 0 : rounded).ToString("0.####", CultureInfo.InvariantCulture);
    }

    static bool SameKey(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
