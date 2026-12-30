using FazStellarisModmanager.Core.Descriptors;

namespace FazStellarisModmanager.Core.Conditions;

/// <summary>An if with the else_if and else entries that follow it: together they are one condition.</summary>
internal static class IfChain
{
    public static bool Is(PdxEntry e, string key) => e.Value is PdxBlock && e.Key.Equals(key, StringComparison.OrdinalIgnoreCase);

    /// <summary>The chain that starts with the if at <paramref name="i"/>; <paramref name="i"/> moves to its last entry.</summary>
    public static List<PdxEntry> Take(IReadOnlyList<PdxEntry> entries, ref int i)
    {
        var branches = new List<PdxEntry> { entries[i] };
        while (i + 1 < entries.Count && Is(entries[i + 1], "else_if")) branches.Add(entries[++i]);
        if (i + 1 < entries.Count && Is(entries[i + 1], "else")) branches.Add(entries[++i]);
        return branches;
    }

    public static List<PdxBlock> Limits(PdxEntry branch) =>
        ((PdxBlock)branch.Value).Entries.Where(e => Is(e, "limit")).Select(e => (PdxBlock)e.Value).ToList();

    /// <summary>What the branch asks: everything but its limit.</summary>
    public static List<PdxEntry> Contents(PdxEntry branch) => ((PdxBlock)branch.Value).Entries.Where(e => !Is(e, "limit")).ToList();

    /// <summary>An if without a limit, an else with one, or an else inside a branch: what the game makes of it isn't known.</summary>
    public static bool IsUnusual(IEnumerable<PdxEntry> branches) => branches.Any(b =>
        Is(b, "if") && Limits(b).Count == 0 || Is(b, "else") && Limits(b).Count > 0
        || Contents(b).Any(e => Is(e, "else") || Is(e, "else_if")));
}
