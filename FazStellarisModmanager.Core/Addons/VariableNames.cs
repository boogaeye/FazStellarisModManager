using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>Finds the names of the variables that the scripts of the game and the mods use.</summary>
public static class VariableNames
{
    static readonly string[] Folders = ["events", "common"];

    static readonly Regex Use = new(
        """(?<![A-Za-z0-9_])(?:(?:set|change|check|subtract|multiply|divide|modulo|round)_variable\s*=\s*\{[^{}]*?\bwhich|is_variable_set)\s*=\s*"?(?<name>[^\s"{}=<>#]+)""",
        RegexOptions.Compiled);

    static readonly Regex Name = new(@"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.Compiled);

    /// <summary>Whether a tech can change a variable of this name: letters, digits and _, so not one of another object or with a parameter in it.</summary>
    public static bool IsValid(string name) => Name.IsMatch(name);

    /// <summary>
    /// Every valid name (see <see cref="IsValid"/>) that a variable effect or trigger in events/ or common/ uses, sorted, once each (any
    /// case) with the first source, and its first file in load order, that uses it. Files a later source replaces don't count. Reads every
    /// script file, so it takes a moment.
    /// </summary>
    public static IReadOnlyList<VariableInfo> Find(IReadOnlyList<ContentSource> sources, ICollection<string> warnings, CancellationToken ct = default)
    {
        var order = sources.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => x.i);
        var files = Folders.SelectMany(folder => MarketCatalog.Winners(sources, folder)).OrderBy(f => order[f.Source]).ToArray();
        var found = new List<string>[files.Length];
        var warned = new List<string>[files.Length];
        Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, i =>
            found[i] = MarketCatalog.TryRead(files[i].Source, files[i].Rel, warned[i] = []) is { } text ? In(text) : []);
        foreach (var warning in warned.SelectMany(w => w)) warnings.Add(warning);

        var names = new Dictionary<string, VariableInfo>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < files.Length; i++)
            foreach (var name in found[i])
                names.TryAdd(name, new VariableInfo(name, files[i].Source.Name, files[i].Rel));
        return names.Values.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static List<string> In(string text)
    {
        var names = new List<string>();
        if (!text.Contains("variable", StringComparison.Ordinal)) return names; // most files, found without the pattern
        foreach (Match m in Use.Matches(text))
        {
            var name = m.Groups["name"].Value;
            if (IsValid(name) && !IsComment(text, m.Index)) names.Add(name);
        }
        return names;
    }

    static bool IsComment(string text, int index)
    {
        var line = text.LastIndexOf((char)10, index) + 1;
        return text.AsSpan(line, index - line).Contains('#');
    }
}
