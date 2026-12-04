using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Core.Saves;

public enum ResourceGroup { Economy, Research, Strategic, Mods }

/// <summary>One resource as the Live Game page shows it. <see cref="ModName"/> is the mod that adds it (Mods group only).</summary>
public sealed record ResourceDef(string Key, string Name, ResourceGroup Group, string? IconUri, string? ModName, bool Hidden, int Order);

/// <summary>
/// Names, icons and groups of every resource (base game and mods) of the current list, plus the localised names of the economic
/// categories. Immutable; keys match case-insensitively.
/// </summary>
public sealed class ResourceCatalog
{
    readonly Dictionary<string, ResourceDef> _byKey;
    readonly IReadOnlyDictionary<string, string> _categoryNames;

    ResourceCatalog(IEnumerable<ResourceDef> defs, IReadOnlyDictionary<string, string>? categoryNames)
    {
        _byKey = new Dictionary<string, ResourceDef>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in defs) _byKey[d.Key] = d;
        _categoryNames = new Dictionary<string, string>(categoryNames ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
    }

    public static ResourceCatalog Empty { get; } = new([], null);

    public static ResourceCatalog Of(IEnumerable<ResourceDef> defs, IReadOnlyDictionary<string, string>? categoryNames = null) =>
        new(defs, categoryNames);

    public IEnumerable<ResourceDef> All => _byKey.Values.OrderBy(d => d.Order);

    public static ResourceCatalog From(MarketCatalog market, IReadOnlySet<string> baseKeys, IReadOnlyDictionary<string, string> categoryNames)
    {
        var defs = market.Resources.Select((info, i) =>
        {
            var inBase = baseKeys.Contains(info.Key);
            var group = IsResearch(info.Key) ? ResourceGroup.Research
                : !inBase ? ResourceGroup.Mods
                : info.Category?.ToLowerInvariant() switch
                {
                    "strategic" or "rare" => ResourceGroup.Strategic,
                    _ => ResourceGroup.Economy,
                };
            return new ResourceDef(info.Key, info.Name, group, info.IconUri, group == ResourceGroup.Mods ? info.SourceName : null, info.Hidden, i);
        });
        return new ResourceCatalog(defs, categoryNames);
    }

    public static ResourceCatalog Load(IReadOnlyList<ContentSource> sources, IconCache icons, ICollection<string> warnings, CancellationToken ct = default)
    {
        var loc = Localisation.Load(sources, warnings);
        var market = MarketCatalog.Build(sources, loc, warnings, ct);
        var sprites = SpriteIndex.Build(sources, warnings, ct);
        market = market.LoadIcons(sources, sprites, icons);

        var baseKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources.Where(s => s.IsBaseGame))
            foreach (var rel in source.Files(MarketCatalog.ResourcesFolder, ".txt"))
            {
                ct.ThrowIfCancellationRequested();
                if (MarketCatalog.TryRead(source, rel, warnings) is { } text)
                    foreach (var e in ParadoxScriptParser.Parse(text).Entries)
                        if (e.Value is PdxBlock && !e.Key.StartsWith('@')) baseKeys.Add(e.Key);
            }

        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (source, rel) in MarketCatalog.Winners(sources, "common/economic_categories"))
        {
            ct.ThrowIfCancellationRequested();
            if (MarketCatalog.TryRead(source, rel, warnings) is not { } text) continue;
            foreach (var e in ParadoxScriptParser.Parse(text).Entries)
                if (e.Value is PdxBlock && !e.Key.StartsWith('@') && loc.Get(e.Key) is { Length: > 0 } name) names[e.Key] = name;
        }
        return From(market, baseKeys, names);
    }

    public ResourceDef Find(string key) =>
        _byKey.TryGetValue(key, out var d) ? d : new ResourceDef(key, Pretty(key), IsResearch(key) ? ResourceGroup.Research : ResourceGroup.Mods, null, null, false, int.MaxValue);

    public string CategoryName(string category) =>
        _categoryNames.TryGetValue(category, out var n) ? n
        : category.Equals("none", StringComparison.OrdinalIgnoreCase) ? "Other"
        : Pretty(category);

    public static bool IsResearch(string key) =>
        key.Equals("physics_research", StringComparison.OrdinalIgnoreCase)
        || key.Equals("society_research", StringComparison.OrdinalIgnoreCase)
        || key.Equals("engineering_research", StringComparison.OrdinalIgnoreCase);

    public static string Pretty(string key)
    {
        var s = key.Replace('_', ' ').Trim();
        return s.Length == 0 ? key : char.ToUpperInvariant(s[0]) + s[1..];
    }
}
