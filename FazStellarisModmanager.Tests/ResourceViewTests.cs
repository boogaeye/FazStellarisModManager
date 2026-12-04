using FazStellarisModmanager.Core.Saves;

namespace FazStellarisModmanager.Tests;

public class ResourceViewTests
{
    static SaveCountry Me() =>
        new(1, "default", "Name", new Dictionary<string, string>(), "Adj", null, 1, 100, 200, 300, 400, 500, 600, 700, 800, [], []);

    static GameSnapshot Snap(ResourceSharing? sharing, bool techOnly = false) =>
        new("Save", "2300.01.01", "v", "x.sav", DateTime.UtcNow, [new SavePlayer("Host", 1)], [Me()]) { Sharing = sharing, TechOnly = techOnly };

    static ResourceDef Def(string key, ResourceGroup g, int order, string? mod = null, bool hidden = false) =>
        new(key, ResourceCatalog.Pretty(key), g, null, mod, hidden, order);

    [Fact]
    public void State_reports_each_reason_there_is_nothing_to_show()
    {
        var withData = Me() with { Resources = new Dictionary<string, ResourceAmounts>() };
        Assert.Equal(ResourcePanel.TechOnly, ResourceView.State(Snap(ResourceSharing.Own, techOnly: true), withData));
        Assert.Equal(ResourcePanel.NoViewer, ResourceView.State(Snap(ResourceSharing.Own), null));
        Assert.Equal(ResourcePanel.NotShared, ResourceView.State(Snap(ResourceSharing.Off), withData));
        Assert.Equal(ResourcePanel.NoData, ResourceView.State(Snap(ResourceSharing.Own), Me()));
        Assert.Equal(ResourcePanel.Ready, ResourceView.State(Snap(ResourceSharing.Own), withData));
        Assert.Equal(ResourcePanel.Ready, ResourceView.State(Snap(null), withData));
    }

    [Fact]
    public void CanCompare_only_when_unfiltered_or_everyone()
    {
        Assert.True(ResourceView.CanCompare(Snap(null)));
        Assert.True(ResourceView.CanCompare(Snap(ResourceSharing.Everyone)));
        Assert.False(ResourceView.CanCompare(Snap(ResourceSharing.Own)));
        Assert.False(ResourceView.CanCompare(Snap(ResourceSharing.Off)));
    }

    [Fact]
    public void Cards_group_order_and_leave_out_hidden_and_empty()
    {
        var catalog = ResourceCatalog.Of([
            Def("energy", ResourceGroup.Economy, 0),
            Def("minerals", ResourceGroup.Economy, 1),
            Def("physics_research", ResourceGroup.Research, 2),
            Def("giga_x", ResourceGroup.Mods, 3, "Giga"),
            Def("hidden_r", ResourceGroup.Economy, 4, hidden: true),
        ]);
        var me = Me() with
        {
            Resources = new Dictionary<string, ResourceAmounts>
            {
                ["energy"] = new(100, 5),
                ["minerals"] = new(0, 0.01),
                ["physics_research"] = new(null, 12),
                ["giga_x"] = new(10, 0),
                ["hidden_r"] = new(5, 1),
                ["mystery"] = new(3, 0),
            },
        };

        var groups = ResourceView.Cards(me, catalog);

        Assert.Equal([ResourceGroup.Economy, ResourceGroup.Research, ResourceGroup.Mods], groups.Select(g => g.Group));
        Assert.Equal(["energy"], groups[0].Cards.Select(c => c.Def.Key));
        Assert.Equal(["physics_research"], groups[1].Cards.Select(c => c.Def.Key));
        Assert.Equal(["giga_x", "mystery"], groups[2].Cards.Select(c => c.Def.Key));
        Assert.Equal("energy", ResourceView.DefaultSelection(groups));
    }

    [Fact]
    public void DefaultSelection_falls_back_to_first_card_then_null()
    {
        var catalog = ResourceCatalog.Of([Def("minerals", ResourceGroup.Economy, 0)]);
        var me = Me() with { Resources = new Dictionary<string, ResourceAmounts> { ["minerals"] = new(5, 1) } };
        Assert.Equal("minerals", ResourceView.DefaultSelection(ResourceView.Cards(me, catalog)));
        Assert.Null(ResourceView.DefaultSelection([]));
    }

    [Fact]
    public void Breakdown_sums_categories_and_sorts_each_side()
    {
        var catalog = ResourceCatalog.Of([], new Dictionary<string, string> { ["subject_tax"] = "Subject Taxes" });
        var me = Me() with
        {
            Budget = new CountryBudget(
                [new("subject_tax", "energy", 4547.7), new("planet_buildings", "energy", 133.9), new("planet_buildings", "energy", 10), new("country_base", "minerals", 21)],
                [new("ships", "energy", 1623.2), new("none", "energy", 3)]),
        };

        var b = ResourceView.Breakdown(me, "energy", catalog)!;

        Assert.Equal(["Subject Taxes", "Planet buildings"], b.Income.Select(l => l.Name));
        Assert.Equal(4547.7, b.Income[0].Amount, 6);
        Assert.Equal(143.9, b.Income[1].Amount, 6);
        Assert.Equal(4691.6, b.IncomeTotal, 6);
        Assert.Equal(["Ships", "Other"], b.Expenses.Select(l => l.Name));
        Assert.Equal(1623.2, b.Expenses[0].Amount, 6);
        Assert.Equal(3, b.Expenses[1].Amount, 6);
        Assert.Equal(1626.2, b.ExpenseTotal, 6);
        Assert.Null(ResourceView.Breakdown(Me(), "energy", catalog));
    }

    [Fact]
    public void Compact_formats_stockpiles()
    {
        Assert.Equal("560", ResourceFormat.Compact(560.24));
        Assert.Equal("1,441", ResourceFormat.Compact(1441));
        Assert.Equal("10.0K", ResourceFormat.Compact(10000));
        Assert.Equal("166.0K", ResourceFormat.Compact(166030.7604));
        Assert.Equal("1.2M", ResourceFormat.Compact(1234567));
        Assert.Equal("2.5B", ResourceFormat.Compact(2.5e9));
        Assert.Equal("−1,500", ResourceFormat.Compact(-1500));
    }

    [Fact]
    public void Net_formats_signs_and_zero()
    {
        Assert.Equal("+28.5", ResourceFormat.Net(28.5));
        Assert.Equal("+11.5", ResourceFormat.Net(11.5));
        Assert.Equal("+5", ResourceFormat.Net(5));
        Assert.Equal("+471", ResourceFormat.Net(471.2));
        Assert.Equal("+39.2K", ResourceFormat.Net(39162.04));
        Assert.Equal("−12.9K", ResourceFormat.Net(-12908.2));
        Assert.Equal("−3", ResourceFormat.Net(-3));
        Assert.Equal("±0", ResourceFormat.Net(0));
        Assert.Equal("±0", ResourceFormat.Net(0.04));
        Assert.Equal("±0", ResourceFormat.Net(-0.04));
    }

    [Fact]
    public void Units_are_promoted_when_the_rounded_figure_reaches_the_next_one()
    {
        Assert.Equal("1.0M", ResourceFormat.Compact(999_960));
        Assert.Equal("+1.0M", ResourceFormat.Net(999_960));
        Assert.Equal("10.0K", ResourceFormat.Compact(9_999.6));
        Assert.Equal("+10.0K", ResourceFormat.Net(9_999.6));
        Assert.Equal("1.0B", ResourceFormat.Compact(999_960_000));
        Assert.Equal("0", ResourceFormat.Compact(-0.3));
    }

    [Fact]
    public void ExactNet_and_NetWhole_show_full_figures()
    {
        Assert.Equal("+47,757.3", ResourceFormat.ExactNet(47757.3));
        Assert.Equal("−12,908.2", ResourceFormat.ExactNet(-12908.2));
        Assert.Equal("±0", ResourceFormat.ExactNet(0.04));
        Assert.Equal("+56,066", ResourceFormat.NetWhole(56066.2));
        Assert.Equal("−16,904", ResourceFormat.NetWhole(-16904));
        Assert.Equal("±0", ResourceFormat.NetWhole(0));
    }

    [Fact]
    public void Exact_shows_one_decimal()
    {
        Assert.Equal("166,030.8", ResourceFormat.Exact(166030.7604));
        Assert.Equal("−22,000.0", ResourceFormat.Exact(-22000));
    }
}
