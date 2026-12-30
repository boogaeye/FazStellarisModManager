using System.Globalization;
using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Conditions;
using FazStellarisModmanager.Core.Descriptors;

namespace FazStellarisModmanager.Core.Technology;

/// <summary>A technology a perk gives, with how (for the badge).</summary>
public sealed record PerkTech(string TechKey, GrantSource Grant);

/// <summary>
/// An event variable of the empire that taking the perk changes. <see cref="Value"/> is what is added, with its sign ("+1", "-2"), or for
/// <see cref="IsSet"/> what it becomes.
/// </summary>
public sealed record VariableChange(string Variable, bool IsSet, string Value)
{
    public override string ToString() => IsSet ? $"{Variable} = {Value}" : $"{Variable} {Value}";
}

/// <summary>
/// An ascension perk that gives technologies. <see cref="Texts"/>: effects the game only describes. <see cref="NeedsTechs"/> and
/// <see cref="NeedsPerks"/>: named in <see cref="Possible"/>, any of them may be an alternative. <see cref="Possible"/> and
/// <see cref="Potential"/> are as written, with the constants of the perk's own file filled in.
/// </summary>
public sealed record AscensionPerk(
    string Key,
    string Name,
    string? Description,
    TechSourceRef Source,
    IReadOnlyList<PerkTech> Gives,
    IReadOnlyList<StatBonus> Bonuses,
    IReadOnlyList<string> Texts,
    IReadOnlyList<VariableChange> Variables,
    IReadOnlyList<string> NeedsTechs,
    IReadOnlyList<string> NeedsPerks,
    PdxBlock? Possible,
    PdxBlock? Potential);

/// <summary>Part of a text: with a key it is the name of a technology or perk that can be opened.</summary>
public sealed record TextPiece(string Text, string? Key = null, bool IsPerk = false);

/// <summary>A line of a perk's requirements; Mark is null without a live game, Children for "One of" and conditional parts.</summary>
public sealed record PerkRequirement(string Text, Truth? Mark, IReadOnlyList<PerkRequirement> Children);

/// <summary>Finds the ascension perks that give technologies, and words and judges what they require.</summary>
public static class AscensionPerks
{
    public const string Folder = "ascension_perks";

    const int MaxDepth = 8;

    /// <summary>potential = { always = no }: leftovers for old saves that can't be picked.</summary>
    internal static bool IsHidden(PdxBlock perk) =>
        perk.GetBlock("potential")?.Entries.Any(e => Is(e, "always") && e.Value is string s && s.Equals("no", StringComparison.OrdinalIgnoreCase)) == true;

    internal static IReadOnlyList<AscensionPerk> Build(GrantFiles files, GrantIndex grants, IReadOnlyDictionary<string, Tech> techs, Localisation loc,
        IReadOnlyDictionary<string, string> globals)
    {
        var gives = grants.All.Where(g => g.Source.KindFolder == Folder)
            .GroupBy(g => g.Source.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => new PerkTech(x.Tech, x.Source)).ToList(), StringComparer.OrdinalIgnoreCase);

        // The last definition of a key is the perk.
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var winners = new Dictionary<string, (string Key, PdxBlock Block, ParsedFile File)>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files.Common)
        {
            if (!file.Src.File.Split('/')[1].Equals(Folder, StringComparison.OrdinalIgnoreCase)) continue;
            known.UnionWith(file.DefinedOnly ?? []);
            foreach (var e in file.Root.Entries)
                if (e.Value is PdxBlock block && !e.Key.StartsWith('@'))
                {
                    known.Add(e.Key);
                    winners[e.Key] = (e.Key, block, file);
                }
        }

        var walker = new EffectWalker(files.Library, MaxDepth, walkCreateCountryEffect: false);
        var perks = new List<AscensionPerk>();
        foreach (var (key, written, file) in winners.Values.Where(w => gives.ContainsKey(w.Key)))
        {
            var locals = file.Root.Entries.Where(e => e.Key.StartsWith('@') && e.Value is string)
                .GroupBy(e => e.Key[1..], StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => (string)g.Last().Value, StringComparer.OrdinalIgnoreCase);
            var block = Prepare(written, locals, files.Library, 0);
            var possible = block.GetBlock("possible");
            var (needsTechs, needsPerks) = Needs(possible, loc.ScriptedTriggers);
            perks.Add(new AscensionPerk(
                key,
                Name(loc, key),
                loc.Get(key + "_desc"),
                file.Src,
                gives[key].OrderBy(g => techs[g.TechKey].Tier ?? 0).ThenBy(g => techs[g.TechKey].Name, StringComparer.OrdinalIgnoreCase).ToList(),
                TechDetailsBuilder.Bonuses(block.GetBlock("modifier"), loc, locals, globals),
                Texts(block, loc, gives[key].Select(g => techs[g.TechKey].Name).ToList()),
                Variables(walker, block, globals),
                needsTechs.Select(t => techs.TryGetValue(t, out var tech) ? tech.Key : null).OfType<string>().Distinct().ToList(),
                // Versions of one perk share its name: one of them is enough, if possible one that is shown itself.
                needsPerks.Where(p => known.Contains(p) && !p.Equals(key, StringComparison.OrdinalIgnoreCase))
                    .GroupBy(p => Name(loc, p), StringComparer.OrdinalIgnoreCase).Select(g => g.FirstOrDefault(gives.ContainsKey) ?? g.First()).ToList(),
                possible,
                block.GetBlock("potential")));
        }
        return perks.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static string Name(Localisation loc, string key) => UnlockScanner.UnlockName(loc, Folder, key);

    /// <summary>Perks whose name, key or a technology given contains <paramref name="text"/> (all when blank), by name.</summary>
    public static IEnumerable<AscensionPerk> Search(TechDatabase db, string? text)
    {
        var s = text?.Trim() ?? "";
        bool Has(string value) => value.Contains(s, StringComparison.OrdinalIgnoreCase);
        return db.Perks.Where(p => Has(p.Name) || Has(p.Key) || p.Gives.Any(g => Has(g.TechKey) || Has(db.Techs[g.TechKey].Name)));
    }

    /// <summary>
    /// The perk's requirements as the game lists them, marked for the empire. Branches of an if that don't apply to it are left out;
    /// where that can't be told, each is listed with its condition.
    /// </summary>
    public static IReadOnlyList<PerkRequirement> Requirements(AscensionPerk perk, TechDatabase db, EmpireFacts? facts) =>
        perk.Possible is { } possible ? new RequirementText(db, facts).List(possible.Entries) : [];

    /// <summary>
    /// Whether the game offers the perk to the empire at all, leaving out the condition that it has not been taken yet. Null without facts.
    /// </summary>
    public static Truth? Offered(AscensionPerk perk, TechDatabase db, EmpireFacts? facts) =>
        facts is null ? null : db.Conditions.Evaluate(WithoutTaken(perk.Potential ?? new PdxBlock(), perk.Key, db.Localisation.ScriptedTriggers), facts).Result;

    static PdxBlock WithoutTaken(PdxBlock block, string key, IReadOnlyDictionary<string, PdxBlock> scriptedTriggers)
    {
        var copy = new PdxBlock();
        foreach (var e in block.Entries)
        {
            if (e.Value is not PdxBlock inner)
            {
                if (!(IsValue(e, "no") && IsTaken(e with { Value = "yes" }, 0))) copy.Entries.Add(e);
            }
            else if (Is(e, "not") || Is(e, "nor"))
            {
                var rest = Of(inner.Entries.Where(x => !IsTaken(x, 0)));
                if (rest.Entries.Count > 0) copy.Entries.Add(e with { Value = rest });
            }
            else copy.Entries.Add(Is(e, "and") || Is(e, "hidden_trigger") || Is(e, "custom_tooltip")
                ? e with { Value = WithoutTaken(inner, key, scriptedTriggers) } : e);
        }
        return copy;

        // has_ascension_perk = <this perk>, or a scripted trigger that asks nothing else.
        bool IsTaken(PdxEntry e, int depth) => Is(e, "has_ascension_perk") ? IsValue(e, key)
            : depth < MaxDepth && IsValue(e, "yes") && scriptedTriggers.TryGetValue(e.Key, out var body)
                && body.Entries.Count > 0 && body.Entries.All(x => IsTaken(x, depth + 1));
    }

    static bool IsValue(PdxEntry e, string value) => e.Op == "=" && e.Value is string s && s.Equals(value, StringComparison.OrdinalIgnoreCase);

    static PdxBlock Of(IEnumerable<PdxEntry> entries)
    {
        var block = new PdxBlock();
        block.Entries.AddRange(entries);
        return block;
    }

    static bool Is(PdxEntry e, string key) => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase);

    // The perk with its inline scripts put in and the constants of its file filled in.
    static PdxBlock Prepare(PdxBlock block, IReadOnlyDictionary<string, string> locals, ScriptLibrary library, int depth)
    {
        var copy = new PdxBlock();
        foreach (var e in block.Entries)
        {
            if (Is(e, "inline_script") && depth < MaxDepth && library.InlineScript(e.Value) is { } script)
                copy.Entries.AddRange(Prepare(script, locals, library, depth + 1).Entries);
            else copy.Entries.Add(e with { Value = e.Value is PdxBlock b ? Prepare(b, locals, library, depth) : Fill((string)e.Value) });
        }
        copy.Items.AddRange(block.Items);
        return copy;

        string Fill(string value) => value.StartsWith('@') && locals.ContainsKey(value[1..]) ? ScriptedVariables.Resolve(value, locals, locals) : value;
    }

    static List<string> Texts(PdxBlock perk, Localisation loc, IReadOnlyList<string> given)
    {
        var keys = new[] { perk, perk.GetBlock("modifier"), perk.GetBlock("on_enabled") }.OfType<PdxBlock>()
            .SelectMany(b => b.Entries).Where(e => Is(e, "custom_tooltip") || Is(e, "custom_tooltip_with_modifiers"))
            .Select(e => e.Value).OfType<string>();
        return keys.Select(loc.Get).OfType<string>().Where(t => t.Length > 0 && !OnlyListsGiven(t)).Distinct().ToList();

        // "Research options gained:" and the names: the panel lists them with their icons anyway.
        bool OnlyListsGiven(string text)
        {
            var lines = text.Split('\n').Select(l => l.Trim(' ', '-', '•', '\t')).Where(l => l.Length > 0 && !l.EndsWith(':')).ToList();
            return lines.Count > 0 && lines.All(l => given.Contains(l, StringComparer.OrdinalIgnoreCase));
        }
    }

    /// <summary>The text with the names of the technologies and perks <paramref name="perk"/> needs as pieces of their own.</summary>
    public static IReadOnlyList<TextPiece> Pieces(AscensionPerk perk, TechDatabase db, string text)
    {
        var names = perk.NeedsTechs.Select(k => (Name: db.Techs[k].Name, Key: k, IsPerk: false))
            .Concat(perk.NeedsPerks.Select(k => (Name: db.PerkName(k), Key: k, IsPerk: true)))
            .Where(n => n.Name.Length > 0).OrderByDescending(n => n.Name.Length).ToList();
        if (names.Count == 0) return [new TextPiece(text)];
        var pieces = new List<TextPiece>();
        var at = 0;
        foreach (Match m in Regex.Matches(text, $@"(?<!\w)(?:{string.Join('|', names.Select(n => Regex.Escape(n.Name)))})(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            if (m.Index > at) pieces.Add(new TextPiece(text[at..m.Index]));
            var name = names.First(n => n.Name.Equals(m.Value, StringComparison.OrdinalIgnoreCase));
            pieces.Add(new TextPiece(m.Value, name.Key, name.IsPerk));
            at = m.Index + m.Length;
        }
        if (at < text.Length) pieces.Add(new TextPiece(text[at..]));
        return pieces;
    }

    // Variables changed on the empire itself. Setting one to 0, or to what is otherwise added, only starts it.
    static List<VariableChange> Variables(EffectWalker walker, PdxBlock perk, IReadOnlyDictionary<string, string> globals)
    {
        if (perk.GetBlock("on_enabled") is not { } effects) return [];
        var found = new List<(string Name, bool IsSet, string Value)>();
        walker.Walk(effects, (e, place) =>
        {
            if (!Is(e, "set_variable") && !Is(e, "change_variable")) return false;
            if (place.Scopes.IsEmpty && e.Value is PdxBlock b && b.GetString("which") is { } name && b.GetString("value") is { } value)
                found.Add((name, Is(e, "set_variable"), ScriptedVariables.Resolve(value, globals, globals)));
            return true;
        });
        return found
            .Where(f => !(f.IsSet && found.Any(c => !c.IsSet && c.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase) && (Number(f.Value) == 0 || c.Value == f.Value))))
            .Select(f => new VariableChange(f.Name, f.IsSet, Number(f.Value) is not { } n ? (f.IsSet ? "" : "+ ") + f.Value
                : n.ToString(f.IsSet ? "0.###" : "+0.###;-0.###;+0", CultureInfo.InvariantCulture)))
            .Distinct().ToList();

        static double? Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    // Technologies and perks asked for, not those ruled out or only part of an if's limit.
    static (List<string> Techs, List<string> Perks) Needs(PdxBlock? possible, IReadOnlyDictionary<string, PdxBlock> scriptedTriggers)
    {
        var (techs, perks) = (new List<string>(), new List<string>());
        if (possible is not null) Walk(possible, 0);
        return (techs, perks);

        void Walk(PdxBlock block, int depth)
        {
            foreach (var e in block.Entries)
            {
                if (e.Value is PdxBlock inner)
                {
                    if (e.Key.ToLowerInvariant() is "and" or "or" or "hidden_trigger" or "custom_tooltip" or "if" or "else_if" or "else") Walk(inner, depth);
                }
                else if (e.Op != "=") continue;
                else if (Is(e, "has_technology")) techs.Add((string)e.Value);
                else if (Is(e, "has_ascension_perk")) perks.Add((string)e.Value);
                else if (depth < MaxDepth && ((string)e.Value).Equals("yes", StringComparison.OrdinalIgnoreCase) && scriptedTriggers.TryGetValue(e.Key, out var body))
                    Walk(body, depth + 1);
            }
        }
    }

    // Words requirements and marks each line on its own.
    sealed class RequirementText(TechDatabase db, EmpireFacts? facts)
    {
        public List<PerkRequirement> List(IReadOnlyList<PdxEntry> entries)
        {
            var list = new List<PerkRequirement>();
            for (var i = 0; i < entries.Count; i++)
                list.AddRange(IfChain.Is(entries[i], "if") ? Chain(IfChain.Take(entries, ref i)) : One(entries[i]));
            return list;
        }

        Truth? Mark(IEnumerable<PdxEntry> entries) => facts is null ? null : db.Conditions.Evaluate(Of(entries), facts).Result;

        List<PerkRequirement> One(PdxEntry e)
        {
            if (e.Value is not PdxBlock block) return [Line(e)];
            switch (e.Key.ToLowerInvariant())
            {
                case "or":
                    // Several conditions of one alternative belong together.
                    var alternatives = block.Entries.Select(x => (Entry: x, Lines: One(x))).Where(x => x.Lines.Count > 0)
                        .Select(x => x.Lines.Count == 1 ? x.Lines[0] : new PerkRequirement("All of", Mark([x.Entry]), x.Lines)).ToList();
                    return alternatives.Count == 1 ? alternatives : [new PerkRequirement("One of", Mark([e]), alternatives)];
                case "and" or "hidden_trigger":
                    return List(block.Entries);
                case "custom_tooltip":
                    var text = (block.GetString("fail_text") ?? block.GetString("text") ?? block.GetString("success_text")) is { } key ? db.Localisation.Get(key) : null;
                    return string.IsNullOrWhiteSpace(text)
                        ? List(block.Entries.Where(x => !ConditionEvaluator.IsTooltipText(x.Key)).ToList())
                        : [new PerkRequirement(text.Trim(), Mark([e]), [])];
                default:
                    return [Line(e)];
            }
        }

        PerkRequirement Line(PdxEntry e) => new(Describe([e]), Mark([e]), []);

        string Describe(IEnumerable<PdxEntry> entries)
        {
            var block = Of(entries);
            var text = db.Localisation.Describe(block);
            // Nothing the wording knows about: as written.
            return text == "always" ? PdxScriptPrinter.Print(block).Trim() : text;
        }

        List<PerkRequirement> Chain(List<PdxEntry> branches)
        {
            if (IfChain.IsUnusual(branches)) return [new PerkRequirement(Describe(branches), Mark(branches), [])];
            var list = new List<PerkRequirement>();
            foreach (var branch in branches)
            {
                var limits = IfChain.Limits(branch).SelectMany(l => l.Entries).ToList();
                var contents = IfChain.Contents(branch);
                var isElse = IfChain.Is(branch, "else");
                var holds = facts is null ? Truth.Unknown : isElse ? Truth.True : IfChain.Limits(branch).Count == 0 ? Truth.Unknown : Mark(limits)!.Value;
                if (holds == Truth.False) continue;
                var lines = List(contents);
                // The only branch that applies is asked like any other requirement.
                if (holds == Truth.True && list.Count == 0) return lines;
                // Whether this branch applies isn't known (an earlier one may): met only when what it asks for is.
                Truth? mark = Mark(contents) is { } met ? met == Truth.True ? Truth.True : Truth.Unknown : null;
                if (lines.Count > 0) list.Add(new PerkRequirement(limits.Count == 0 ? "Otherwise" : "If " + Describe(limits), mark, lines));
                if (holds == Truth.True) break;
            }
            return list;
        }
    }
}
