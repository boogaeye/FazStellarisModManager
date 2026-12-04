namespace FazStellarisModmanager.Core.Saves;

/// <summary>Why the resources panel shows what it shows.</summary>
public enum ResourcePanel { TechOnly, NoViewer, NotShared, NoData, Ready }

public sealed record ResourceCard(ResourceDef Def, double? Stockpile, double Net);

public sealed record ResourceCardGroup(ResourceGroup Group, IReadOnlyList<ResourceCard> Cards);

public sealed record BreakdownLine(string Name, double Amount);

public sealed record ResourceBreakdown(double IncomeTotal, IReadOnlyList<BreakdownLine> Income, double ExpenseTotal, IReadOnlyList<BreakdownLine> Expenses);

/// <summary>Pure logic behind the "my empire" resources panel of the Live Game page.</summary>
public static class ResourceView
{
    public static ResourcePanel State(GameSnapshot snapshot, SaveCountry? me) =>
        snapshot.TechOnly ? ResourcePanel.TechOnly
        : me is null ? ResourcePanel.NoViewer
        : snapshot.Sharing == ResourceSharing.Off ? ResourcePanel.NotShared
        : me.Resources is null ? ResourcePanel.NoData
        : ResourcePanel.Ready;

    /// <summary>Whether other empires' resources can be compared: an unfiltered local snapshot or a host sharing with everyone.</summary>
    public static bool CanCompare(GameSnapshot snapshot) => snapshot.Sharing is null or ResourceSharing.Everyone;

    public static IReadOnlyList<ResourceCardGroup> Cards(SaveCountry me, ResourceCatalog catalog)
    {
        if (me.Resources is null) return [];
        return me.Resources
            .Select(kv => new ResourceCard(catalog.Find(kv.Key), kv.Value.Stockpile, kv.Value.Net))
            .Where(c => !c.Def.Hidden && !((c.Stockpile is null || IsZero(c.Stockpile.Value)) && IsZero(c.Net)))
            .GroupBy(c => c.Def.Group)
            .OrderBy(g => g.Key)
            .Select(g => new ResourceCardGroup(g.Key, g.OrderBy(c => c.Def.Order).ThenBy(c => c.Def.Key, StringComparer.Ordinal).ToList()))
            .ToList();
    }

    public static string? DefaultSelection(IReadOnlyList<ResourceCardGroup> groups)
    {
        var all = groups.SelectMany(g => g.Cards).ToList();
        return all.FirstOrDefault(c => c.Def.Key.Equals("energy", StringComparison.OrdinalIgnoreCase))?.Def.Key ?? all.FirstOrDefault()?.Def.Key;
    }

    public static ResourceBreakdown? Breakdown(SaveCountry me, string resource, ResourceCatalog catalog)
    {
        if (me.Budget is null) return null;
        var income = Side(me.Budget.Income, resource, catalog);
        var expenses = Side(me.Budget.Expenses, resource, catalog);
        return new ResourceBreakdown(income.Sum(l => l.Amount), income, expenses.Sum(l => l.Amount), expenses);
    }

    static List<BreakdownLine> Side(IReadOnlyList<BudgetLine> lines, string resource, ResourceCatalog catalog) =>
        lines.Where(l => l.Resource.Equals(resource, StringComparison.OrdinalIgnoreCase))
            .GroupBy(l => catalog.CategoryName(l.Category))
            .Select(g => new BreakdownLine(g.Key, g.Sum(l => l.Amount)))
            .OrderByDescending(l => l.Amount).ThenBy(l => l.Name, StringComparer.Ordinal)
            .ToList();

    public static bool IsZero(double value) => Math.Abs(value) < 0.05;
}
