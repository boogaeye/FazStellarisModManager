namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// One tech of common/technology as the current list loads it (the last definition of the key). <see cref="Area"/> is as written (null when
/// absent); <see cref="Tier"/> is null when absent or not a number after resolving variables. <see cref="Icon"/> is the icon name, the key
/// when the definition has none.
/// </summary>
public sealed record TechInfo(string Key, string Name, string? Area, int? Tier, bool IsRepeatable, string Icon);

/// <summary>A tech category of common/technology/category, with its localised name (else the key).</summary>
public sealed record TechCategoryInfo(string Key, string Name);

/// <summary>
/// A regular ethic of common/ethics (or gestalt consciousness), with its localised name (else the key) and the keys of its fanatic and
/// absolute (Stellaris 4.6) variants when those ethics exist. <see cref="IconUri"/> stays null until <see cref="TechAddonCatalog.LoadIcons"/>.
/// </summary>
public sealed record EthicInfo(string Key, string Name, string? FanaticKey, string? AbsoluteKey = null, string? IconUri = null);

/// <summary>
/// A modifier a tech can give. <see cref="Category"/> is as the game's modifiers.log lists it (e.g. "Countries, AI Economy"), null when the
/// list didn't come from the log. <see cref="Name"/> is the localised name (mod_&lt;key&gt;), null when there is none.
/// </summary>
public sealed record ModifierInfo(string Key, string? Category, string? Name);

/// <summary>What a custom tech can require besides techs and ethics.</summary>
public enum RequirementKind { Perk, Tradition, Civic, Origin }

/// <summary>
/// An ascension perk, tradition (a tree's adopt and finish entries too), civic or origin of the mod list, with its localised name (else the
/// key) and the source of its last definition. <see cref="Icon"/> is as written (a path or sprite name), for a tree's adopt and finish
/// entries the tree's sprite; null when there is none, and the key then names the icon. <see cref="NeverOffered"/>: a perk that is only left
/// for old saves (its potential is always = no).
/// </summary>
public sealed record RequirementInfo(RequirementKind Kind, string Key, string Name, string SourceName, string? Icon = null, bool NeverOffered = false);

/// <summary>A variable the scripts use, with the first source and file that does. Scripts don't say which kind of object it is on.</summary>
public sealed record VariableInfo(string Name, string SourceName, string File);
