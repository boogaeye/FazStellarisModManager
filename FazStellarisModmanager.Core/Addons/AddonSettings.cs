using System.Text.Json.Serialization;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// The addons built into the generated Faz Addons mod; off by default. The addons are the <see cref="Marketplace"/> (null means its
/// defaults: on, nothing changed), the custom <see cref="Technologies"/> (null means none) and the <see cref="VassalTerms"/> (null means
/// none). Throughout, a null value means "unchanged from the game".
/// </summary>
public sealed record AddonSettings(bool Enabled = false, MarketplaceSettings? Marketplace = null, TechnologiesSettings? Technologies = null,
    VassalTermsSettings? VassalTerms = null)
{
    /// <summary>
    /// True when Faz Addons may have something to build: addons are on, and the Marketplace sets values, Technologies holds techs or Vassal
    /// Terms holds custom types, groups or changes. Apply builds it only then; values equal to the game's or items with errors can still leave
    /// nothing to load (see <see cref="AddonOutput.HasChanges"/>).
    /// </summary>
    [JsonIgnore]
    public bool MayChangeGame => ActiveAddons.Count > 0;

    /// <summary>The names of the addons that may change the game (see <see cref="MayChangeGame"/>): "Marketplace", "Technologies", "Vassal Terms"; none while addons are off.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> ActiveAddons
    {
        get
        {
            var names = new List<string>();
            if (!Enabled) return names;
            if (Marketplace is { Enabled: true, ChangeCount: > 0 }) names.Add("Marketplace");
            if (Technologies is { Enabled: true, Techs.Count: > 0 }) names.Add("Technologies");
            if (VassalTerms is { Enabled: true, IsEmpty: false }) names.Add("Vassal Terms");
            return names;
        }
    }

    /// <summary>A copy without the overrides that equal the game's current values (see <see cref="MarketplaceSettings.Normalize"/>); techs are kept as they are.</summary>
    public AddonSettings Normalize(MarketCatalog catalog) => Marketplace is null ? this : this with { Marketplace = Marketplace.Normalize(catalog) };
}

/// <summary>
/// Galactic Market changes: the market rules (NEconomy defines) and per-resource overrides keyed by resource key.
/// Compares by value, including the <see cref="Resources"/> entries (an empty map equals null).
/// </summary>
public sealed record MarketplaceSettings(
    bool Enabled = true,
    int? MaxBaseAmounts = null,          // NEconomy.MARKET_MAX_BASE_AMOUNTS
    double? TradeFeeBase = null,         // NEconomy.MARKET_TRADE_FEE_BASE
    double? TradeFeeMin = null,          // NEconomy.MARKET_TRADE_FEE_MIN
    int? MinFluctuation = null,          // NEconomy.MARKET_MIN_FLUCTUATION_FROM_BASE_PRICE
    int? MaxFluctuation = null,          // NEconomy.MARKET_MAX_FLUCTUATION_FROM_BASE_PRICE
    IReadOnlyDictionary<string, ResourceOverride>? Resources = null,
    bool GalacticMarketNeedsStock = true) // resources put on the market reach the Galactic Market once a Community member has some in stock, as the game's own do
{
    /// <summary>How many values are set: each market rule plus each field of each resource override.</summary>
    [JsonIgnore]
    public int ChangeCount =>
        new object?[] { MaxBaseAmounts, TradeFeeBase, TradeFeeMin, MinFluctuation, MaxFluctuation }.Count(v => v is not null)
        + (Resources?.Values.Sum(r => r.ChangeCount) ?? 0);

    /// <summary>
    /// A copy without the values that change nothing in <paramref name="catalog"/>: market rules equal to the current defines (doubles
    /// compared at 4 decimals), and per resource: see <see cref="ResourceOverride.Normalize"/>. Overrides of resources the catalog doesn't
    /// have are kept, so a mod that is off for a while doesn't lose its settings. Empty overrides are dropped, and no overrides left gives
    /// null <see cref="Resources"/>.
    /// </summary>
    public MarketplaceSettings Normalize(MarketCatalog catalog)
    {
        Dictionary<string, ResourceOverride>? resources = null;
        foreach (var (key, value) in (Resources ?? new Dictionary<string, ResourceOverride>()).OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var normalized = catalog.Find(key) is { } resource ? value.Normalize(resource, catalog) : value;
            if (normalized.IsEmpty) continue;
            (resources ??= new Dictionary<string, ResourceOverride>(StringComparer.OrdinalIgnoreCase))[key] = normalized;
        }
        return this with
        {
            MaxBaseAmounts = MaxBaseAmounts is not > 0 || MaxBaseAmounts == catalog.MaxBaseAmounts ? null : MaxBaseAmounts,
            TradeFeeBase = SameDouble(TradeFeeBase, catalog.TradeFeeBase) ? null : TradeFeeBase,
            TradeFeeMin = SameDouble(TradeFeeMin, catalog.TradeFeeMin) ? null : TradeFeeMin,
            MinFluctuation = MinFluctuation == catalog.MinFluctuation ? null : MinFluctuation,
            MaxFluctuation = MaxFluctuation == catalog.MaxFluctuation ? null : MaxFluctuation,
            Resources = resources,
        };
    }

    static bool SameDouble(double? value, double? game) =>
        value is { } v && game is { } g && Math.Round(v, 4) == Math.Round(g, 4);

    public bool Equals(MarketplaceSettings? other) =>
        other is not null && Enabled == other.Enabled && MaxBaseAmounts == other.MaxBaseAmounts && TradeFeeBase == other.TradeFeeBase
        && TradeFeeMin == other.TradeFeeMin && MinFluctuation == other.MinFluctuation && MaxFluctuation == other.MaxFluctuation
        && SameResources(Resources, other.Resources) && GalacticMarketNeedsStock == other.GalacticMarketNeedsStock;

    public override int GetHashCode() =>
        HashCode.Combine(Enabled, MaxBaseAmounts, TradeFeeBase, TradeFeeMin, MinFluctuation, MaxFluctuation, Resources?.Count ?? 0, GalacticMarketNeedsStock);

    static bool SameResources(IReadOnlyDictionary<string, ResourceOverride>? a, IReadOnlyDictionary<string, ResourceOverride>? b)
    {
        if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
        if (a is null || b is null) return true;
        foreach (var (key, value) in a)
            if (!b.TryGetValue(key, out var other) || value != other) return false;
        return true;
    }
}

/// <summary>Changes to one resource. <see cref="AiTrades"/> adds it to (or removes it from) both NAI lists of resources the AI may buy and sell.</summary>
public sealed record ResourceOverride(bool? OnMarket = null, int? MarketAmount = null, int? MarketPrice = null,
    bool? Tradable = null, bool? AiTrades = null, int? BaseStorage = null)
{
    [JsonIgnore]
    public bool IsEmpty => ChangeCount == 0;

    [JsonIgnore]
    public int ChangeCount => new object?[] { OnMarket, MarketAmount, MarketPrice, Tradable, AiTrades, BaseStorage }.Count(v => v is not null);

    /// <summary>
    /// A copy without the values that change nothing for <paramref name="resource"/>: anything equal to the current value; a bundle size or
    /// price that isn't positive, or for a resource that stays off the market; AI trades already in force (true when the AI both buys and
    /// sells it, false when it does neither); a base storage for a resource without <c>max</c>, or with <c>fixed_max_amount</c>, or negative.
    /// </summary>
    public ResourceOverride Normalize(ResourceInfo resource, MarketCatalog catalog)
    {
        var onMarket = OnMarket == resource.OnMarket ? null : OnMarket;
        var staysOn = onMarket ?? resource.OnMarket;
        var buys = catalog.AiBuys(resource.Key);
        var sells = catalog.AiSells(resource.Key);
        return new ResourceOverride(
            onMarket,
            staysOn && MarketAmount is > 0 && MarketAmount != resource.MarketAmount ? MarketAmount : null,
            staysOn && MarketPrice is > 0 && MarketPrice != resource.MarketPrice ? MarketPrice : null,
            Tradable == resource.Tradable ? null : Tradable,
            AiTrades switch
            {
                true when buys && sells => null,
                false when !buys && !sells => null,
                _ => AiTrades,
            },
            resource.Max is null || resource.FixedMax || BaseStorage is not >= 0 || BaseStorage == resource.Max ? null : BaseStorage);
    }
}

/// <summary>
/// Custom technologies Faz Addons adds, in the order they are listed and built. Compares by value, including the <see cref="Techs"/>
/// (an empty list equals null).
/// </summary>
public sealed record TechnologiesSettings(bool Enabled = true, IReadOnlyList<CustomTech>? Techs = null)
{
    public bool Equals(TechnologiesSettings? other) => other is not null && Enabled == other.Enabled && Items.Same(Techs, other.Techs);

    public override int GetHashCode() => HashCode.Combine(Enabled, Techs?.Count ?? 0);
}

/// <summary>
/// One custom technology; the defaults are the base game's repeatables'. <see cref="Ethics"/> are regular ethic keys (e.g.
/// ethic_authoritarian, whose fanatic and absolute variants count too) or ethic_gestalt_consciousness, any of which allows it; <see cref="Prerequisites"/>
/// are tech keys; <see cref="Modifiers"/> apply per level on repeatables, and <see cref="CostPerLevel"/> only counts for them. All of the
/// <see cref="Perks"/> and <see cref="Traditions"/> are needed, and any one of the <see cref="Civics"/> and of the <see cref="Origins"/>.
/// <see cref="Variables"/> of the empire change each time it is researched (at every level), and players read <see cref="VariablesText"/>
/// about it. Compares by value, including the lists (in order; an empty list equals null). <see cref="TechValidator"/> says whether it can
/// be built.
/// </summary>
public sealed record CustomTech(
    string Key, string Name, string Description, string Icon,
    string Area = "society", string Category = "statecraft", int Tier = 5,
    bool Repeatable = true, bool Rare = false,
    int Cost = 50000, int CostPerLevel = 5000, int Weight = 15,
    IReadOnlyList<string>? Ethics = null,
    IReadOnlyList<string>? Prerequisites = null,
    IReadOnlyList<TechModifier>? Modifiers = null,
    IReadOnlyList<string>? Perks = null,
    IReadOnlyList<string>? Traditions = null,
    IReadOnlyList<string>? Civics = null,
    IReadOnlyList<string>? Origins = null,
    IReadOnlyList<TechVariable>? Variables = null,
    string VariablesText = "")
{
    public bool Equals(CustomTech? other) =>
        other is not null && Key == other.Key && Name == other.Name && Description == other.Description && Icon == other.Icon
        && Area == other.Area && Category == other.Category && Tier == other.Tier && Repeatable == other.Repeatable && Rare == other.Rare
        && Cost == other.Cost && CostPerLevel == other.CostPerLevel && Weight == other.Weight
        && Items.Same(Ethics, other.Ethics) && Items.Same(Prerequisites, other.Prerequisites) && Items.Same(Modifiers, other.Modifiers)
        && Items.Same(Perks, other.Perks) && Items.Same(Traditions, other.Traditions) && Items.Same(Civics, other.Civics)
        && Items.Same(Origins, other.Origins) && Items.Same(Variables, other.Variables) && VariablesText == other.VariablesText;

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Key);
        hash.Add(Name);
        hash.Add(Description);
        hash.Add(Icon);
        hash.Add(Area);
        hash.Add(Category);
        hash.Add(Tier);
        hash.Add(Repeatable);
        hash.Add(Rare);
        hash.Add(Cost);
        hash.Add(CostPerLevel);
        hash.Add(Weight);
        hash.Add(Ethics?.Count ?? 0);
        hash.Add(Prerequisites?.Count ?? 0);
        hash.Add(Modifiers?.Count ?? 0);
        hash.Add(Perks?.Count ?? 0);
        hash.Add(Traditions?.Count ?? 0);
        hash.Add(Civics?.Count ?? 0);
        hash.Add(Origins?.Count ?? 0);
        hash.Add(Variables?.Count ?? 0);
        hash.Add(VariablesText);
        return hash.ToHashCode();
    }
}

/// <summary>
/// An event variable of the empire (as events and mods use them) that researching a custom tech changes: <see cref="Value"/> is added to it,
/// or with <see cref="Set"/> becomes its value.
/// </summary>
public sealed record TechVariable(string Name, double Value, bool Set = false);

/// <summary>One effect of a custom tech: modifier key and value (per level on repeatables).</summary>
public sealed record TechModifier(string Key, double Value);

/// <summary>
/// Overlord's subject agreements: the custom subject types (agreement presets) and resource groups (Contribution term values) Faz Addons
/// adds, in the order they are listed and built, plus changes to the game's own: the contribution ranges and defaults of built-in types
/// (<see cref="BaseTypeEdits"/>) and the resources and value weight of built-in groups (<see cref="BaseGroupEdits"/>). Compares by value,
/// including the lists (an empty list equals null). <see cref="VassalValidator"/> says what can be built.
/// </summary>
public sealed record VassalTermsSettings(
    bool Enabled = true,
    IReadOnlyList<SubjectType>? Types = null,
    IReadOnlyList<TypeEdit>? BaseTypeEdits = null,
    IReadOnlyList<ResourceGroup>? Groups = null,
    IReadOnlyList<GroupEdit>? BaseGroupEdits = null)
{
    /// <summary>No custom types or groups and no changes to built-in ones.</summary>
    [JsonIgnore]
    public bool IsEmpty => (Types?.Count ?? 0) + (BaseTypeEdits?.Count ?? 0) + (Groups?.Count ?? 0) + (BaseGroupEdits?.Count ?? 0) == 0;

    public bool Equals(VassalTermsSettings? other) =>
        other is not null && Enabled == other.Enabled && Items.Same(Types, other.Types) && Items.Same(BaseTypeEdits, other.BaseTypeEdits)
        && Items.Same(Groups, other.Groups) && Items.Same(BaseGroupEdits, other.BaseGroupEdits);

    public override int GetHashCode() =>
        HashCode.Combine(Enabled, Types?.Count ?? 0, BaseTypeEdits?.Count ?? 0, Groups?.Count ?? 0, BaseGroupEdits?.Count ?? 0);
}

/// <summary>
/// A subject type's contribution range for one resource group, as fractions of the subject's monthly production (positive: the subject pays
/// the overlord; negative: the overlord pays the subject), and the value an agreement starts at. The game allows multiples of 0.05 between
/// -0.75 and 0.75.
/// </summary>
public sealed record GroupRange(string Group, double Min, double Max, double Default = 0);

/// <summary>
/// One custom subject type (an agreement preset). <see cref="Icon"/> is a sprite name; <see cref="CopiedFrom"/> is the preset it was copied
/// from (informational); <see cref="Terms"/> maps discrete terms to their default values; <see cref="Contribution"/> has one entry per resource
/// group the type may use (groups without one aren't allowed; it is the range of level I, and of every level when <see cref="Levels"/> is
/// null); <see cref="RequirementsFrom"/> is the preset whose potential is copied ("" means anyone may offer it). The bonuses are always on
/// while an agreement of the type runs: <see cref="SubjectBonuses"/> for the subject, <see cref="OverlordBonuses"/> for the overlord.
/// <see cref="Levels"/> null means the type is not a specialist. <see cref="Blocked"/> holds the term values agreements of the type can't use
/// (see <see cref="VassalValidator.IsBlockable"/>); <see cref="FullDiplomaticWeight"/> leaves out the game's −50% diplomatic weight for subjects
/// (the type is excluded from <see cref="VassalValidator.DiplomaticWeightValue"/>). Compares by value, including the terms, ranges, bonuses and
/// blocked values (in order; an empty map or list equals null).
/// </summary>
public sealed record SubjectType(
    string Key, string Name, string Description, string Flavor, string Icon,
    string CopiedFrom,
    IReadOnlyDictionary<string, string>? Terms = null,
    IReadOnlyList<GroupRange>? Contribution = null,
    string RequirementsFrom = "",
    bool PlayersCanPick = true,  // false -> hidden = yes
    bool AiProposes = true,      // false -> should_ai_use_for_proposals = no
    int OverlordWeight = 50, int SubjectWeight = 50,
    IReadOnlyList<Bonus>? SubjectBonuses = null,
    IReadOnlyList<Bonus>? OverlordBonuses = null,
    SubjectLevels? Levels = null,
    IReadOnlyList<string>? Blocked = null,
    bool FullDiplomaticWeight = false)
{
    public bool Equals(SubjectType? other) =>
        other is not null && Key == other.Key && Name == other.Name && Description == other.Description && Flavor == other.Flavor
        && Icon == other.Icon && CopiedFrom == other.CopiedFrom && Items.Same(Terms, other.Terms) && Items.Same(Contribution, other.Contribution)
        && RequirementsFrom == other.RequirementsFrom && PlayersCanPick == other.PlayersCanPick && AiProposes == other.AiProposes
        && OverlordWeight == other.OverlordWeight && SubjectWeight == other.SubjectWeight
        && Items.Same(SubjectBonuses, other.SubjectBonuses) && Items.Same(OverlordBonuses, other.OverlordBonuses) && Equals(Levels, other.Levels)
        && Items.Same(Blocked, other.Blocked) && FullDiplomaticWeight == other.FullDiplomaticWeight;

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Key);
        hash.Add(Name);
        hash.Add(Description);
        hash.Add(Flavor);
        hash.Add(Icon);
        hash.Add(CopiedFrom);
        hash.Add(Terms?.Count ?? 0);
        hash.Add(Contribution?.Count ?? 0);
        hash.Add(RequirementsFrom);
        hash.Add(PlayersCanPick);
        hash.Add(AiProposes);
        hash.Add(OverlordWeight);
        hash.Add(SubjectWeight);
        hash.Add(SubjectBonuses?.Count ?? 0);
        hash.Add(OverlordBonuses?.Count ?? 0);
        hash.Add(Levels);
        hash.Add(Blocked?.Count ?? 0);
        hash.Add(FullDiplomaticWeight);
        return hash.ToHashCode();
    }
}

/// <summary>
/// One modifier a subject type gives and its value. <see cref="Once"/> only matters for the overlord's bonuses: false adds the value up once
/// per subject, true gives it once however many subjects there are; it is ignored in a level's bonuses (perks).
/// </summary>
public sealed record Bonus(string Modifier, double Value, bool Once = false);

/// <summary>
/// The levels of a specialist subject type (like the game's Bulwark): <see cref="Icon"/> is one of the game's specialist sprites (bulwark,
/// scholarium or prospectorium), <see cref="LikedEthic"/> and <see cref="DislikedEthic"/> are regular ethic keys or ethic_gestalt_consciousness
/// ("" for none), and <see cref="Steps"/> are the levels, 1 to 3, index 0 being level I. Compares by value, including the steps in order (an
/// empty list equals null).
/// </summary>
public sealed record SubjectLevels(string Icon, string LikedEthic = "", string DislikedEthic = "", IReadOnlyList<SubjectLevel>? Steps = null)
{
    public bool Equals(SubjectLevels? other) =>
        other is not null && Icon == other.Icon && LikedEthic == other.LikedEthic && DislikedEthic == other.DislikedEthic && Items.Same(Steps, other.Steps);

    public override int GetHashCode() => HashCode.Combine(Icon, LikedEthic, DislikedEthic, Steps?.Count ?? 0);
}

/// <summary>
/// One level of a specialist type. <see cref="Years"/> is the years at 100 loyalty to reach it from the previous level (ignored for level I);
/// <see cref="Subject"/> and <see cref="Overlord"/> are the bonuses it gives (<see cref="Bonus.Once"/> is ignored); <see cref="Contribution"/>
/// (levels II and III only; <see cref="GroupRange.Default"/> is ignored) holds the ranges that differ from the previous level, null for the
/// same as the previous level. <see cref="SubjectPerk"/> and <see cref="OverlordPerk"/> name the perks of its bonuses (blank: the generated name,
/// see <see cref="VassalValidator.PerkName"/>). Compares by value, including the lists (an empty list equals null).
/// </summary>
public sealed record SubjectLevel(
    double Years = 0,
    IReadOnlyList<Bonus>? Subject = null,
    IReadOnlyList<Bonus>? Overlord = null,
    IReadOnlyList<GroupRange>? Contribution = null,
    string SubjectPerk = "",
    string OverlordPerk = "")
{
    public bool Equals(SubjectLevel? other) =>
        other is not null && Years.Equals(other.Years) && Items.Same(Subject, other.Subject) && Items.Same(Overlord, other.Overlord)
        && Items.Same(Contribution, other.Contribution) && SubjectPerk == other.SubjectPerk && OverlordPerk == other.OverlordPerk;

    public override int GetHashCode() =>
        HashCode.Combine(Years, Subject?.Count ?? 0, Overlord?.Count ?? 0, Contribution?.Count ?? 0, SubjectPerk, OverlordPerk);
}

/// <summary>
/// New contribution ranges and defaults for a built-in subject type (preset key), one entry per resource group it changes. For a game specialist,
/// <see cref="Levels"/> holds the ranges of its levels II and III (an empty list equals null).
/// </summary>
public sealed record TypeEdit(string Type, IReadOnlyList<GroupRange> Contribution, IReadOnlyList<LevelRanges>? Levels = null)
{
    public bool Equals(TypeEdit? other) =>
        other is not null && Type == other.Type && Items.Same(Contribution, other.Contribution) && Items.Same(Levels, other.Levels);

    public override int GetHashCode() => HashCode.Combine(Type, Contribution?.Count ?? 0, Levels?.Count ?? 0);
}

/// <summary>The ranges of a game specialist's level II or III (<see cref="GroupRange.Default"/> is ignored).</summary>
public sealed record LevelRanges(int Level, IReadOnlyList<GroupRange> Contribution)
{
    public bool Equals(LevelRanges? other) => other is not null && Level == other.Level && Items.Same(Contribution, other.Contribution);

    public override int GetHashCode() => HashCode.Combine(Level, Contribution?.Count ?? 0);
}

/// <summary>
/// One custom resource group (a Contribution term value): the resources it covers, its value weight (subsidy_multiplier), the range for the
/// subject types without an entry of their own, and the presets whose agreements show it (null or empty: all). Compares by value.
/// </summary>
public sealed record ResourceGroup(
    string Key, string Name, IReadOnlyList<string> Resources,
    double Weight = 1, double BaseMin = 0, double BaseMax = 0,
    IReadOnlyList<string>? ShownFor = null)
{
    public bool Equals(ResourceGroup? other) =>
        other is not null && Key == other.Key && Name == other.Name && Items.Same(Resources, other.Resources) && Weight.Equals(other.Weight)
        && BaseMin.Equals(other.BaseMin) && BaseMax.Equals(other.BaseMax) && Items.Same(ShownFor, other.ShownFor);

    public override int GetHashCode() => HashCode.Combine(Key, Name, Resources?.Count ?? 0, Weight, BaseMin, BaseMax, ShownFor?.Count ?? 0);
}

/// <summary>
/// Changes to a built-in resource group: its resources (null leaves them as they are; an empty list takes them all out, so here an empty list
/// differs from null) and its value weight (null: unchanged).
/// </summary>
public sealed record GroupEdit(string Group, IReadOnlyList<string>? Resources = null, double? Weight = null)
{
    public bool Equals(GroupEdit? other) =>
        other is not null && Group == other.Group && (Resources is null) == (other.Resources is null) && Items.Same(Resources, other.Resources)
        && Weight.Equals(other.Weight);

    public override int GetHashCode() => HashCode.Combine(Group, Resources?.Count ?? -1, Weight);
}

// Value equality for the settings' lists and maps: the same items in the same order (for a map: the same keys with the same values), an
// empty one being the same as none.
file static class Items
{
    public static bool Same<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b)
    {
        if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
        if (a is null || b is null) return true;
        for (var i = 0; i < a.Count; i++)
            if (!EqualityComparer<T>.Default.Equals(a[i], b[i])) return false;
        return true;
    }

    public static bool Same(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b)
    {
        if ((a?.Count ?? 0) != (b?.Count ?? 0)) return false;
        if (a is null || b is null) return true;
        foreach (var (key, value) in a)
            if (!b.TryGetValue(key, out var other) || value != other) return false;
        return true;
    }
}
