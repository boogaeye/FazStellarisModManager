namespace FazStellarisModmanager.Core.Addons;

// Blocked term values and the full diplomatic weight switch of custom subject types: the lines added to the possible of the game's term values
// (written by TermValueFiles), the blocked values' tooltip text, and the preview of those lines.
public static partial class AddonBuilder
{
    // The hidden term of the game's diplomatic weight value (VassalValidator.DiplomaticWeightValue).
    const string NavalCapacityTerm = "naval_capacity";

    // The values a type blocks that can be blocked (see VassalValidator.IsBlockable), as the catalog has them: in the type's order, each once.
    static IEnumerable<AgreementTermValueInfo> BlockedValues(SubjectType t, VassalCatalog catalog) =>
        (t.Blocked ?? [])
            .Where(k => VassalValidator.IsBlockable(catalog, k))
            .Select(k => catalog.FindTermValue(k)!)
            .DistinctBy(v => v.Key, StringComparer.OrdinalIgnoreCase);

    // The line a value gets for a type blocking it, the game's way: a tooltip worded like its own "Not allowed for … preset.".
    static string BlockedLine(SubjectType t) =>
        "custom_tooltip = { fail_text = " + VassalValidator.NotAllowedKey(t.Key) + " NOT = { agreement_preset = " + t.Key + " } }" + FazComment;

    // The line the game's diplomatic weight value gets for a type with the switch, excluding it as the game excludes Doctrinal Proxy.
    static string WeightLine(SubjectType t) => "NOT = { agreement_preset = " + t.Key + " }" + FazComment;

    // The lines to add to the possible of term values, by value key, each with the term a definition must have to get it: the lines of the
    // values the types block (the types in settings order), then the diplomatic weight value's for the types with the switch.
    static Dictionary<string, List<(string Term, string Line)>> PossibleLines(VassalCatalog catalog, IReadOnlyList<SubjectType> types)
    {
        var lines = new Dictionary<string, List<(string Term, string Line)>>(StringComparer.OrdinalIgnoreCase);
        void Add(string key, string term, string line)
        {
            if (!lines.TryGetValue(key, out var list)) lines[key] = list = [];
            list.Add((term, line));
        }
        foreach (var t in types)
            foreach (var v in BlockedValues(t, catalog))
                Add(v.Key, v.Term!, BlockedLine(t));
        foreach (var t in types.Where(t => t.FullDiplomaticWeight))
            Add(VassalValidator.DiplomaticWeightValue, NavalCapacityTerm, WeightLine(t));
        return lines;
    }

    // The lines whose term is the definition's, in one go at the end of its last possible (a possible block added at its end without one).
    static void EditPossible(string text, int open, IReadOnlyList<(string Term, string Line)> lines, string eol, TextEdits edits)
    {
        var (entries, close) = ScriptTextEditor.BlockEntries(text, open);
        var terms = entries.Where(e => !e.IsBlock && SameKey(e.Key, "term")).Select(e => ValueText(text, e)).ToList();
        var own = lines.Where(l => terms.Any(term => SameKey(term, l.Term))).Select(l => l.Line).ToList();
        if (own.Count == 0) return;
        var possible = entries.LastOrDefault(e => e.IsBlock && SameKey(e.Key, "possible"));
        if (possible is null)
        {
            Append(text, open, entries, close, [(0, "possible = {" + FazComment), .. own.Select(l => (1, l)), (0, "}" + FazComment)], eol, edits);
            return;
        }
        var (inner, innerClose) = ScriptTextEditor.BlockEntries(text, possible.ValueStart);
        Append(text, possible.ValueStart, inner, innerClose, own.Select(l => (0, l)).ToList(), eol, edits);
    }

    // The tooltip of each type with a value it blocks, worded as the game's own (not_allowed_for_scholarium).
    static string BlockedLocalisation(IReadOnlyList<SubjectType> types, VassalCatalog catalog) =>
        string.Concat(types
            .Where(t => BlockedValues(t, catalog).Any())
            .Select(t => Loc(VassalValidator.NotAllowedKey(t.Key), "$TRIGGER_FAIL$Not allowed for §Y" + t.Name + "§! preset.")));

    // The lines a type adds to the game's term values, one per line as "<value key>: <line>": its blocked values', then the diplomatic weight
    // value's when it has the switch.
    static string GameLines(SubjectType t, VassalCatalog catalog) =>
        string.Concat(BlockedValues(t, catalog).Select(v => v.Key + ": " + BlockedLine(t) + Lf))
        + (t.FullDiplomaticWeight ? VassalValidator.DiplomaticWeightValue + ": " + WeightLine(t) + Lf : "");
}
