namespace FazStellarisModmanager.Core.Saves;

/// <summary>One Compare row: the scoreboard row plus that empire's resources (null for empires you have not met).</summary>
public sealed record CompareRow(BoardRow Board, IReadOnlyDictionary<string, ResourceAmounts>? Resources);

/// <summary>The logic behind the Compare table: which rows and columns it shows, how it sorts and how it ranks.</summary>
public static class ResourceCompare
{
    public static IReadOnlyList<CompareRow> Rows(GameSnapshot snapshot, int viewerId, bool playersOnly)
    {
        var resources = snapshot.Countries.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().Resources);
        return LiveBoard.Build(snapshot, viewerId)
            .Where(b => !playersOnly || b.IsViewer || b.PlayerName is not null)
            .Select(b => new CompareRow(b, b.Known ? resources.GetValueOrDefault(b.Id) : null))
            .ToList();
    }

    /// <summary>Resource keys to show (null group = all): visible, in the group, non-zero somewhere (stockpile or net) among the known rows.</summary>
    public static IReadOnlyList<string> Columns(IReadOnlyList<CompareRow> rows, ResourceGroup? group, ResourceCatalog catalog)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.Where(r => r.Board.Known && r.Resources is not null))
            foreach (var (key, amounts) in row.Resources!)
                if (!ResourceView.IsZero(amounts.Stockpile ?? 0) || !ResourceView.IsZero(amounts.Net))
                    keys.Add(key);
        return keys
            .Select(k => (Key: k, Def: catalog.Find(k)))
            .Where(x => !x.Def.Hidden && (group is null || x.Def.Group == group))
            .OrderBy(x => x.Def.Group).ThenBy(x => x.Def.Order).ThenBy(x => x.Def.Key, StringComparer.Ordinal)
            .Select(x => x.Key)
            .ToList();
    }

    /// <summary>The figure compared: net income for income mode and for research, else the stockpile. Null for unknown rows.</summary>
    public static double? Value(CompareRow row, string key, bool income)
    {
        if (!row.Board.Known) return null;
        var amounts = row.Resources is { } r && r.TryGetValue(key, out var a) ? a : null;
        if (amounts is null) return 0;
        return income || ResourceCatalog.IsResearch(key) ? amounts.Net : amounts.Stockpile ?? 0;
    }

    /// <summary>Known rows by value (best first, or worst first), ties by victory rank; unknown rows last in either direction.</summary>
    public static IReadOnlyList<CompareRow> Sort(IReadOnlyList<CompareRow> rows, string key, bool income, bool worstFirst)
    {
        var known = rows.Where(r => r.Board.Known);
        var ordered = worstFirst
            ? known.OrderBy(r => Value(r, key, income) ?? 0)
            : known.OrderByDescending(r => Value(r, key, income) ?? 0);
        return ordered.ThenBy(r => r.Board.Rank).ThenBy(r => r.Board.Id)
            .Concat(rows.Where(r => !r.Board.Known).OrderBy(r => r.Board.Rank).ThenBy(r => r.Board.Id))
            .ToList();
    }

    /// <summary>Country id to column to 1-based rank among the known rows (highest first, ties share: 1, 1, 3). Unknown rows have no entry.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyDictionary<string, int>> Ranks(IReadOnlyList<CompareRow> rows, IReadOnlyList<string> columns, bool income)
    {
        var known = rows.Where(r => r.Board.Known).ToList();
        var result = new Dictionary<int, IReadOnlyDictionary<string, int>>();
        var perRow = known.ToDictionary(r => r.Board.Id, _ => new Dictionary<string, int>());
        foreach (var key in columns)
        {
            var values = known.Select(r => Value(r, key, income) ?? 0).ToList();
            for (var i = 0; i < known.Count; i++)
                perRow[known[i].Board.Id][key] = 1 + values.Count(v => v > values[i]);
        }
        foreach (var (id, ranks) in perRow) result[id] = ranks;
        return result;
    }
}
