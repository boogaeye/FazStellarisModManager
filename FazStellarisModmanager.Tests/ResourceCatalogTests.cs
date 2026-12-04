using FazStellarisModmanager.Core.Saves;
using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class ResourceCatalogTests
{
    const string Mod = "Gigastructural Engineering";

    static MarketFixture Fixture() => new MarketFixture()
        .Base("common/strategic_resources/00_r.txt", """
            energy = { category = basic }
            trade = { category = advanced }
            unity = { category = other }
            physics_research = { category = other }
            volatile_motes = { category = strategic }
            nanites = { category = rare }
            secret = { category = other visibility_prerequisite = { always = no } }
            """)
        .Mod(Mod, "common/strategic_resources/giga.txt", """
            giga_sr_negative_mass = { category = rare }
            energy = { category = basic }
            """)
        .Base("common/economic_categories/00_c.txt", """
            subject_tax = { }
            planet_jobs = { }
            """)
        .Base("localisation/english/00_l_english.yml", "\uFEFFl_english:\n subject_tax:0 \"Subject Taxes\"\n giga_sr_negative_mass:0 \"Negative Mass\"\n");

    [Fact]
    public void Groups_follow_category_and_source()
    {
        using var fx = Fixture();
        using var tmp = new TempDir();

        var c = ResourceCatalog.Load(fx.Sources, new IconCache(tmp.Path), fx.Warnings);

        Assert.Equal(ResourceGroup.Research, ResourceCatalog.Empty.Find("physics_research").Group);
        Assert.Equal(ResourceGroup.Economy, c.Find("energy").Group);
        Assert.Null(c.Find("energy").ModName);
        Assert.Equal(ResourceGroup.Economy, c.Find("trade").Group);
        Assert.Equal(ResourceGroup.Economy, c.Find("unity").Group);
        Assert.Equal(ResourceGroup.Research, c.Find("physics_research").Group);
        Assert.Equal(ResourceGroup.Strategic, c.Find("volatile_motes").Group);
        Assert.Equal(ResourceGroup.Strategic, c.Find("nanites").Group);
        var giga = c.Find("giga_sr_negative_mass");
        Assert.Equal(ResourceGroup.Mods, giga.Group);
        Assert.Equal("Negative Mass", giga.Name);
        Assert.Equal(Mod, giga.ModName);
        Assert.True(c.Find("secret").Hidden);
        Assert.True(c.Find("trade").Order < c.Find("volatile_motes").Order);
    }

    [Fact]
    public void Categories_use_their_localised_names()
    {
        using var fx = Fixture();
        using var tmp = new TempDir();

        var c = ResourceCatalog.Load(fx.Sources, new IconCache(tmp.Path), fx.Warnings);

        Assert.Equal("Subject Taxes", c.CategoryName("subject_tax"));
        Assert.Equal("Planet jobs", c.CategoryName("planet_jobs"));
        Assert.Equal("Other", c.CategoryName("none"));
    }

    [Fact]
    public void Unknown_key_falls_back_to_mods_with_a_readable_name()
    {
        var d = ResourceCatalog.Empty.Find("acot_sr_dark_energy");

        Assert.Equal(ResourceGroup.Mods, d.Group);
        Assert.Equal("Acot sr dark energy", d.Name);
        Assert.Null(d.IconUri);
        Assert.False(d.Hidden);
    }

    [Fact]
    public void Empty_catalog_names_categories_from_keys() =>
        Assert.Equal("Subject tax", ResourceCatalog.Empty.CategoryName("subject_tax"));
}
