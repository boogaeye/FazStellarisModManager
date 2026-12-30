namespace FazStellarisModmanager.Core.Technology;

/// <summary>A technology or perk next to the card; X and Y are its top left corner.</summary>
public sealed record PerkFocusNode(string Key, bool IsPerk, double X, double Y, double Height);

/// <summary>From what the perk needs to the card, or (IsGiven) from the card to a technology it gives.</summary>
public sealed record PerkFocusLine(double X1, double Y1, double X2, double Y2, bool IsGiven);

public sealed record PerkFocusLabel(string Text, double X, double Y);

/// <summary>
/// Where the parts of a perk's Focus view stand: what it needs, the game's perk card and the technologies it gives, side by side,
/// or stacked for a narrow window.
/// </summary>
public sealed record PerkFocusLayout(IReadOnlyList<PerkFocusNode> Needs, double CardX, double CardY, IReadOnlyList<PerkFocusNode> Gives,
    IReadOnlyList<PerkFocusLine> Lines, IReadOnlyList<PerkFocusLabel> Labels, double Width, double Height, bool IsStacked)
{
    public const int NodeWidth = 172, NodeHeight = 40, PerkHeight = 48;

    /// <summary>The size of the game's own entry.</summary>
    public const int CardWidth = 470, CardHeight = 83;

    const int LabelHeight = 24, RowGap = 10, ColumnGap = 34, GivesGap = 36;
    const int NodesPerRow = 3, NodeGap = 12, StackGap = 40;

    public static PerkFocusLayout Build(AscensionPerk perk, bool stacked = false)
    {
        var needs = perk.NeedsPerks.Select(k => new PerkFocusNode(k, true, 0, 0, PerkHeight))
            .Concat(perk.NeedsTechs.Select(k => new PerkFocusNode(k, false, 0, 0, NodeHeight))).ToList();
        var gives = perk.Gives.Select(g => new PerkFocusNode(g.TechKey, false, 0, 0, NodeHeight)).ToList();
        return stacked ? Stacked(needs, gives) : SideBySide(needs, gives);
    }

    static PerkFocusLayout SideBySide(List<PerkFocusNode> needs, List<PerkFocusNode> gives)
    {
        static double Total(List<PerkFocusNode> nodes) => nodes.Sum(n => n.Height) + Math.Max(0, nodes.Count - 1) * RowGap;
        double cardX = needs.Count > 0 ? NodeWidth + ColumnGap : 0, givesX = cardX + CardWidth + GivesGap;
        var height = new[] { Total(needs), CardHeight, Total(gives) }.Max();
        var middle = LabelHeight + height / 2;

        List<PerkFocusNode> Column(List<PerkFocusNode> nodes, double x)
        {
            var y = middle - Total(nodes) / 2;
            return nodes.Select(n =>
            {
                var placed = n with { X = x, Y = y };
                y += n.Height + RowGap;
                return placed;
            }).ToList();
        }

        (needs, gives) = (Column(needs, 0), Column(gives, givesX));
        var labels = new List<PerkFocusLabel> { new("Ascension perk", cardX, 0), new("Gives", givesX, 0) };
        if (needs.Count > 0) labels.Insert(0, new PerkFocusLabel("Needs", 0, 0));
        var lines = needs.Select(n => new PerkFocusLine(NodeWidth, n.Y + n.Height / 2, cardX, middle, false))
            .Concat(gives.Select(n => new PerkFocusLine(cardX + CardWidth, middle, givesX, n.Y + n.Height / 2, true))).ToList();
        return new PerkFocusLayout(needs, cardX, middle - CardHeight / 2.0, gives, lines, labels, givesX + NodeWidth, LabelHeight + height, false);
    }

    static PerkFocusLayout Stacked(List<PerkFocusNode> needs, List<PerkFocusNode> gives)
    {
        const double width = NodesPerRow * NodeWidth + (NodesPerRow - 1) * NodeGap;
        var labels = new List<PerkFocusLabel>();
        double y = 0;

        List<PerkFocusNode> Rows(List<PerkFocusNode> nodes)
        {
            var placed = new List<PerkFocusNode>();
            foreach (var row in nodes.Chunk(NodesPerRow))
            {
                var height = row.Max(n => n.Height);
                var x = (width - row.Length * NodeWidth - (row.Length - 1) * NodeGap) / 2;
                foreach (var n in row)
                {
                    placed.Add(n with { X = x, Y = y + (height - n.Height) / 2 });
                    x += NodeWidth + NodeGap;
                }
                y += height + RowGap;
            }
            y -= RowGap;
            return placed;
        }

        if (needs.Count > 0)
        {
            labels.Add(new PerkFocusLabel("Needs", 0, y));
            y += LabelHeight;
            needs = Rows(needs);
            y += StackGap;
        }
        var cardY = y;
        y += CardHeight + StackGap;
        labels.Add(new PerkFocusLabel("Gives", 0, y - LabelHeight));
        gives = Rows(gives);

        const double centre = width / 2;
        var lines = needs.Select(n => new PerkFocusLine(n.X + NodeWidth / 2.0, n.Y + n.Height, centre, cardY, false))
            .Concat(gives.Select(n => new PerkFocusLine(centre, cardY + CardHeight, n.X + NodeWidth / 2.0, n.Y, true))).ToList();
        return new PerkFocusLayout(needs, (width - CardWidth) / 2, cardY, gives, lines, labels, width, y, true);
    }
}
