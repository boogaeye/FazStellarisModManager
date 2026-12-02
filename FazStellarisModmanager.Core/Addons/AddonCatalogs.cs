namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// What <see cref="AddonBuilder.Build"/> reads of the current game: the <see cref="Market"/> (the winning strategic resources files' bytes),
/// the <see cref="Techs"/> custom techs are checked against, and the <see cref="Vassal"/> agreements (the winning term values and presets files'
/// bytes). The empty catalog of an addon that is off will do.
/// </summary>
public sealed record AddonCatalogs(MarketCatalog Market, TechAddonCatalog Techs, VassalCatalog Vassal)
{
    public static AddonCatalogs Empty { get; } = new(MarketCatalog.Empty, TechAddonCatalog.Empty, VassalCatalog.Empty);
}
