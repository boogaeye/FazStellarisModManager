using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public sealed class PerkFocusLayoutTests : IDisposable
{
    readonly TempDir _tmp = new();
    ContentSource? _source;

    public void Dispose()
    {
        _source?.Dispose();
        _tmp.Dispose();
    }

    PerkFocusLayout Layout(string possible, int gives, bool stacked = false)
    {
        _tmp.Write("base/common/technology/00.txt", string.Join('\n', Enumerable.Range(0, 40).Select(i => $"tech_{i:00} = {{ area = physics tier = 1 cost = 1 }}")));
        _tmp.Write("base/common/ascension_perks/00.txt", $"ap_a = {{ possible = {{ {possible} }} on_enabled = {{ "
            + string.Join(' ', Enumerable.Range(0, gives).Select(i => $"give_technology = tech_{i:00}")) + " } }\nap_b = { }\nap_c = { }");
        _source = ContentSource.FromPath("Base game", Path.Combine(_tmp.Path, "base"), isBaseGame: true);
        var db = TechDatabase.Build([_source]);
        return PerkFocusLayout.Build(db.Perk("ap_a")!, stacked);
    }

    static void NoOverlap(PerkFocusLayout l)
    {
        var boxes = l.Needs.Concat(l.Gives).Select(n => (n.X, n.Y, W: (double)PerkFocusLayout.NodeWidth, H: n.Height))
            .Append((l.CardX, l.CardY, PerkFocusLayout.CardWidth, PerkFocusLayout.CardHeight)).ToList();
        for (var i = 0; i < boxes.Count; i++)
        {
            var a = boxes[i];
            Assert.True(a.X >= 0 && a.Y >= 0 && a.X + a.W <= l.Width && a.Y + a.H <= l.Height, $"{a} is outside {l.Width} x {l.Height}");
            foreach (var b in boxes.Skip(i + 1))
                Assert.False(a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H, $"{a} covers {b}");
        }
    }

    static double Middle(IReadOnlyList<PerkFocusNode> nodes) => (nodes[0].Y + nodes[^1].Y + nodes[^1].Height) / 2;

    [Fact]
    public void Needs_card_and_gives_stand_side_by_side_around_one_middle()
    {
        var l = Layout("has_technology = tech_30 has_ascension_perk = ap_b has_ascension_perk = ap_c has_technology = tech_31", 2);

        Assert.Equal([("ap_b", true), ("ap_c", true), ("tech_30", false), ("tech_31", false)], l.Needs.Select(n => (n.Key, n.IsPerk)));
        Assert.All(l.Needs, n => Assert.Equal(0, n.X));
        Assert.Equal(206, l.CardX);
        Assert.Equal(["tech_00", "tech_01"], l.Gives.Select(n => n.Key));
        Assert.All(l.Gives, n => Assert.Equal(712, n.X));
        var middle = l.CardY + PerkFocusLayout.CardHeight / 2.0;
        Assert.Equal(middle, Middle(l.Needs), 3);
        Assert.Equal(middle, Middle(l.Gives), 3);
        Assert.Equal(["Needs", "Ascension perk", "Gives"], l.Labels.Select(x => x.Text));
        Assert.Equal(884, l.Width);
        NoOverlap(l);

        // A line from each needed node to the card, and from the card to each technology.
        Assert.Equal((4, 2), (l.Lines.Count(x => !x.IsGiven), l.Lines.Count(x => x.IsGiven)));
        Assert.All(l.Lines, x => Assert.Equal(middle, x.IsGiven ? x.Y1 : x.Y2, 3));
        Assert.Contains(l.Lines, x => x is { IsGiven: true, X1: 676, X2: 712 } && x.Y2 == l.Gives[0].Y + 20);
    }

    [Fact]
    public void Without_needs_the_card_is_first()
    {
        var l = Layout("", 1);
        Assert.Empty(l.Needs);
        Assert.Equal((0, 506), (l.CardX, l.Gives[0].X));
        Assert.Equal(["Ascension perk", "Gives"], l.Labels.Select(x => x.Text));
        NoOverlap(l);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Many_technologies_all_get_a_place(bool stacked)
    {
        var l = Layout("has_technology = tech_30 has_technology = not_in_this_tree", 30, stacked);
        Assert.Equal(30, l.Gives.Count);
        Assert.Equal(["tech_30"], l.Needs.Select(n => n.Key));
        NoOverlap(l);
    }

    [Fact]
    public void Stacked_puts_needs_above_and_gives_below_the_card()
    {
        var l = Layout("has_technology = tech_30 has_technology = tech_31 has_technology = tech_32 has_ascension_perk = ap_b", 2, stacked: true);
        Assert.Equal(540, l.Width);
        Assert.All(l.Needs, n => Assert.True(n.Y + n.Height < l.CardY));
        Assert.All(l.Gives, n => Assert.True(n.Y > l.CardY + PerkFocusLayout.CardHeight));
        Assert.Equal(2, l.Needs.Select(n => n.Y + n.Height / 2).Distinct().Count());       // three beside each other, then one
        Assert.Equal(35, l.CardX);
        Assert.Equal(["Needs", "Gives"], l.Labels.Select(x => x.Text));
        Assert.All(l.Lines, x => Assert.Equal(270, x.IsGiven ? x.X1 : x.X2));
        NoOverlap(l);

        Assert.Equal(["Gives"], Layout("", 1, stacked: true).Labels.Select(x => x.Text));
    }
}
