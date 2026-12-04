using FazStellarisModmanager.Core.Saves;

namespace FazStellarisModmanager.Tests;

public class ResourceCompareTests
{
    static ResourceAmounts A(double? stock, double net = 0) => new(stock, net);

    static SaveCountry C(int id, int rank, IReadOnlyList<int>? contacts, Dictionary<string, ResourceAmounts>? res) =>
        new(id, "default", "Empire", new Dictionary<string, string>(), null, null, rank, 10, 1, 2, 3, 4, 5, 6, null, contacts ?? [], [], Resources: res);

    static GameSnapshot S(params SaveCountry[] countries) =>
        new("Save", "2300.01.01", "v", "x.sav", DateTime.UtcNow, [new SavePlayer("Host", 0), new SavePlayer("Guest", 1)], countries);

    static GameSnapshot Four() => S(
        C(0, 1, [1, 2], new() { ["energy"] = A(100, 5), ["physics_research"] = A(0, 12), ["minerals"] = A(0) }),
        C(1, 2, [], new() { ["energy"] = A(300, 7), ["physics_research"] = A(0, 3), ["minerals"] = A(0) }),
        C(2, 3, [], new() { ["energy"] = A(300, 9), ["volatile_motes"] = A(4), ["giga_x"] = A(2), ["hidden_r"] = A(9), ["minerals"] = A(0) }),
        C(3, 4, [], new() { ["energy"] = A(999, 9) }));

    static ResourceCatalog Cat() => ResourceCatalog.Of([
        new("energy", "Energy", ResourceGroup.Economy, null, null, false, 0),
        new("minerals", "Minerals", ResourceGroup.Economy, null, null, false, 1),
        new("volatile_motes", "Motes", ResourceGroup.Strategic, null, null, false, 2),
        new("giga_x", "X", ResourceGroup.Mods, null, "Giga", false, 3),
        new("hidden_r", "Hidden", ResourceGroup.Economy, null, null, true, 4),
    ]);

    [Fact]
    public void Rows_follow_the_scoreboard_and_hide_unknown_resources()
    {
        var rows = ResourceCompare.Rows(Four(), 0, playersOnly: false);
        Assert.Equal([0, 1, 2, 3], rows.Select(r => r.Board.Id));
        Assert.NotNull(rows[0].Resources);
        Assert.False(rows[3].Board.Known);
        Assert.Null(rows[3].Resources);
    }

    [Fact]
    public void Players_only_keeps_you_and_other_players()
    {
        var rows = ResourceCompare.Rows(Four(), 0, playersOnly: true);
        Assert.Equal([0, 1], rows.Select(r => r.Board.Id));
    }

    [Fact]
    public void Research_always_compares_income()
    {
        var rows = ResourceCompare.Rows(Four(), 0, false);
        Assert.Equal(12, ResourceCompare.Value(rows[0], "physics_research", income: false));
    }

    [Fact]
    public void Missing_resource_counts_as_zero()
    {
        var rows = ResourceCompare.Rows(Four(), 0, false);
        Assert.Equal(0, ResourceCompare.Value(rows[1], "volatile_motes", false));
        Assert.Null(ResourceCompare.Value(rows[3], "energy", false));
    }

    [Fact]
    public void Sort_best_first_flips_and_keeps_unknown_last()
    {
        var rows = ResourceCompare.Rows(Four(), 0, false);
        Assert.Equal([1, 2, 0, 3], ResourceCompare.Sort(rows, "energy", false, worstFirst: false).Select(r => r.Board.Id));
        Assert.Equal([0, 1, 2, 3], ResourceCompare.Sort(rows, "energy", false, worstFirst: true).Select(r => r.Board.Id));
    }

    [Fact]
    public void Ranks_share_ties_and_skip_unknown()
    {
        var rows = ResourceCompare.Rows(Four(), 0, false);
        var ranks = ResourceCompare.Ranks(rows, ["energy"], false);
        Assert.Equal(3, ranks[0]["energy"]);
        Assert.Equal(1, ranks[1]["energy"]);
        Assert.Equal(1, ranks[2]["energy"]);
        Assert.False(ranks.ContainsKey(3));
    }

    [Fact]
    public void Columns_skip_hidden_and_all_zero_and_follow_group_order()
    {
        var rows = ResourceCompare.Rows(S(
            C(0, 1, [1], new() { ["energy"] = A(100, 5), ["minerals"] = A(0) }),
            C(1, 2, [], new() { ["energy"] = A(300, 7), ["volatile_motes"] = A(4), ["giga_x"] = A(0, 2), ["hidden_r"] = A(9), ["minerals"] = A(0) })), 0, false);
        var cat = Cat();
        Assert.Equal(["energy", "volatile_motes", "giga_x"], ResourceCompare.Columns(rows, null, cat));
        Assert.Equal(["volatile_motes"], ResourceCompare.Columns(rows, ResourceGroup.Strategic, cat));
    }

    [Fact]
    public void Income_mode_sorts_and_ranks_by_net()
    {
        var rows = ResourceCompare.Rows(Four(), 0, false);
        Assert.Equal([2, 1, 0, 3], ResourceCompare.Sort(rows, "energy", income: true, worstFirst: false).Select(r => r.Board.Id));
        var ranks = ResourceCompare.Ranks(rows, ["energy"], income: true);
        Assert.Equal(3, ranks[0]["energy"]);
        Assert.Equal(2, ranks[1]["energy"]);
        Assert.Equal(1, ranks[2]["energy"]);
    }

    [Fact]
    public void Columns_return_the_rows_own_key_casing()
    {
        var rows = ResourceCompare.Rows(S(C(0, 1, [], new() { ["Energy"] = A(5) })), 0, false);
        var cols = ResourceCompare.Columns(rows, null, Cat());
        Assert.Equal(["Energy"], cols);
        Assert.Equal(5, ResourceCompare.Value(rows[0], cols[0], false));
    }

    [Fact]
    public void Viewer_alone_ranks_first()
    {
        var rows = ResourceCompare.Rows(S(C(0, 1, [], new() { ["energy"] = A(5) }), C(2, 2, [], new() { ["energy"] = A(50) })), 0, playersOnly: true);
        Assert.Single(rows);
        Assert.Equal(1, ResourceCompare.Ranks(rows, ["energy"], false)[0]["energy"]);
    }
}
