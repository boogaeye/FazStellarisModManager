using System.Text.Json;
using System.Text.Json.Serialization;
using FazStellarisModmanager.Core.IO;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>Keeps <see cref="AddonSettings"/> in addons.json (see <see cref="AppPaths.Addons"/>).</summary>
public static class AddonSettingsStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>Missing, unreadable or corrupt files give the defaults (addons off): the game must never get a half-read addon.</summary>
    public static AddonSettings Load(string file)
    {
        if (!File.Exists(file)) return new AddonSettings();
        try { return Clean(JsonSerializer.Deserialize<AddonSettings>(File.ReadAllText(file), Json) ?? new AddonSettings()); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return new AddonSettings(); }
    }

    public static void Save(string file, AddonSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        AtomicFile.WriteAllText(file, JsonSerializer.Serialize(settings, Json));
    }

    /// <summary>
    /// Without "key": null and blank keys, which a hand-edited file or a session host can send; neither means anything. The same goes for
    /// null techs and null items in a tech's lists; a tech's null texts become empty (which the validator reports). Vassal terms are cleaned
    /// the same way: null types, groups, edits, ranges and list items are dropped, null texts become empty, and terms with a null or blank
    /// key or a null value are dropped. The same goes for a type's bonuses, levels (null perk names become empty) and blocked values (blank
    /// ones too, as for term keys) and a type change's level ranges, and a type change's level entries left without ranges are dropped too
    /// (they count as none: see SubjectRanges.HasLevelRanges); levels whose steps are all null stay on with no steps, which the validator
    /// reports.
    /// </summary>
    internal static AddonSettings Clean(AddonSettings s)
    {
        if (s.Marketplace?.Resources is { } resources)
        {
            var kept = new Dictionary<string, ResourceOverride>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in resources.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                if ((ResourceOverride?)value is not null && !string.IsNullOrWhiteSpace(key)) kept[key] = value;
            s = s with { Marketplace = s.Marketplace with { Resources = kept.Count == 0 ? null : kept } };
        }
        if (s.Technologies is { } technologies)
        {
            var techs = (technologies.Techs ?? []).Where(t => (CustomTech?)t is not null).Select(Clean).ToList();
            s = s with { Technologies = technologies with { Techs = techs.Count == 0 ? null : techs } };
        }
        if (s.VassalTerms is { } vassal)
        {
            s = s with
            {
                VassalTerms = vassal with
                {
                    Types = Kept(vassal.Types?.Where(t => (SubjectType?)t is not null).Select(Clean)),
                    BaseTypeEdits = Kept(vassal.BaseTypeEdits?.Where(e => (TypeEdit?)e is not null)
                        .Select(e => e with
                        {
                            Type = e.Type ?? "",
                            Contribution = Ranges(e.Contribution) ?? [],
                            Levels = Kept(e.Levels?.Where(l => (LevelRanges?)l is not null)
                                .Select(l => l with { Contribution = Ranges(l.Contribution) ?? [] })
                                .Where(l => l.Contribution.Count > 0)),
                        })),
                    Groups = Kept(vassal.Groups?.Where(g => (ResourceGroup?)g is not null).Select(Clean)),
                    BaseGroupEdits = Kept(vassal.BaseGroupEdits?.Where(e => (GroupEdit?)e is not null)
                        .Select(e => e with { Group = e.Group ?? "", Resources = e.Resources?.Where(r => (string?)r is not null).ToList() })),
                },
            };
        }
        return s;
    }

    static CustomTech Clean(CustomTech t) => t with
    {
        Key = t.Key ?? "",
        Name = t.Name ?? "",
        Description = t.Description ?? "",
        Icon = t.Icon ?? "",
        Area = t.Area ?? "",
        Category = t.Category ?? "",
        Ethics = Kept(t.Ethics?.Where(e => (string?)e is not null)),
        Prerequisites = Kept(t.Prerequisites?.Where(p => (string?)p is not null)),
        Modifiers = Kept(t.Modifiers?.Where(m => (TechModifier?)m is not null).Select(m => m with { Key = m.Key ?? "" })),
        Perks = Kept(t.Perks?.Where(p => (string?)p is not null)),
        Traditions = Kept(t.Traditions?.Where(p => (string?)p is not null)),
        Civics = Kept(t.Civics?.Where(c => (string?)c is not null)),
        Origins = Kept(t.Origins?.Where(o => (string?)o is not null)),
        Variables = Kept(t.Variables?.Where(v => (TechVariable?)v is not null).Select(v => v with { Name = v.Name ?? "" })),
        VariablesText = t.VariablesText ?? "",
    };

    static SubjectType Clean(SubjectType t)
    {
        var terms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in (t.Terms ?? new Dictionary<string, string>()).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (!string.IsNullOrWhiteSpace(key) && (string?)value is not null) terms[key] = value;
        return t with
        {
            Key = t.Key ?? "",
            Name = t.Name ?? "",
            Description = t.Description ?? "",
            Flavor = t.Flavor ?? "",
            Icon = t.Icon ?? "",
            CopiedFrom = t.CopiedFrom ?? "",
            Terms = terms.Count == 0 ? null : terms,
            Contribution = Ranges(t.Contribution),
            RequirementsFrom = t.RequirementsFrom ?? "",
            SubjectBonuses = Bonuses(t.SubjectBonuses),
            OverlordBonuses = Bonuses(t.OverlordBonuses),
            Levels = t.Levels is { } levels ? Clean(levels) : null,
            Blocked = Kept(t.Blocked?.Where(b => !string.IsNullOrWhiteSpace(b))),
        };
    }

    static SubjectLevels Clean(SubjectLevels l) => l with
    {
        Icon = l.Icon ?? "",
        LikedEthic = l.LikedEthic ?? "",
        DislikedEthic = l.DislikedEthic ?? "",
        Steps = Kept(l.Steps?.Where(s => (SubjectLevel?)s is not null)
            .Select(s => s with
            {
                Subject = Bonuses(s.Subject),
                Overlord = Bonuses(s.Overlord),
                Contribution = Ranges(s.Contribution),
                SubjectPerk = s.SubjectPerk ?? "",
                OverlordPerk = s.OverlordPerk ?? "",
            })),
    };

    static IReadOnlyList<Bonus>? Bonuses(IReadOnlyList<Bonus>? bonuses) =>
        Kept(bonuses?.Where(b => (Bonus?)b is not null).Select(b => b with { Modifier = b.Modifier ?? "" }));

    static ResourceGroup Clean(ResourceGroup g) => g with
    {
        Key = g.Key ?? "",
        Name = g.Name ?? "",
        Resources = g.Resources?.Where(r => (string?)r is not null).ToList() ?? [],
        ShownFor = Kept(g.ShownFor?.Where(p => (string?)p is not null)),
    };

    static IReadOnlyList<GroupRange>? Ranges(IReadOnlyList<GroupRange>? ranges) =>
        Kept(ranges?.Where(r => (GroupRange?)r is not null).Select(r => r with { Group = r.Group ?? "" }));

    static IReadOnlyList<T>? Kept<T>(IEnumerable<T>? items) => items?.ToList() is { Count: > 0 } list ? list : null;
}
