using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Core.Conditions;

/// <summary>
/// What the game and mod files say that conditions depend on. <see cref="Constants"/>: script constants (@name, without the @);
/// <see cref="ShipCategories"/>: graphical culture to its ship_kinds; <see cref="Archetypes"/>: species class to archetype;
/// <see cref="TechPotential"/>: a technology's "Available when", an empty block when it has none and null when it isn't known
/// (no such technology, or an inline script may bring it).
/// Lookups ignore case. Whatever is missing makes a condition undecided.
/// </summary>
public sealed record ConditionData(
    Func<string, PdxBlock?> ScriptedTrigger,
    IReadOnlyDictionary<string, string>? Constants = null,
    IReadOnlyDictionary<string, IReadOnlySet<string>>? ShipCategories = null,
    IReadOnlyDictionary<string, string>? Archetypes = null,
    Func<string, PdxBlock?>? TechPotential = null)
{
    /// <summary>Reads the graphical cultures and species classes of the sources; the rest is given.</summary>
    public static ConditionData From(IReadOnlyList<ContentSource> sources, IReadOnlyDictionary<string, PdxBlock> scriptedTriggers,
        IReadOnlyDictionary<string, string> constants, Func<string, PdxBlock?> techPotential, ICollection<string> warnings, CancellationToken ct = default)
    {
        var categories = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (culture, body) in CommonDefinitions.Load(sources, "common/graphical_culture", warnings, ct))
            if (body.GetBlock("ship_kinds") is { } kinds) categories[culture] = kinds.StringItems.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var archetypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (speciesClass, body) in CommonDefinitions.Load(sources, "common/species_classes", warnings, ct))
            if (body.GetString("archetype") is { } archetype) archetypes[speciesClass] = archetype;
        return new ConditionData(n => scriptedTriggers.TryGetValue(n, out var body) ? body : null, constants, categories, archetypes, techPotential);
    }
}
