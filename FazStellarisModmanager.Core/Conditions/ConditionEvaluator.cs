using System.Globalization;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Saves;

namespace FazStellarisModmanager.Core.Conditions;

public enum Truth { True, False, Unknown }

/// <summary>One condition line with its result; Children for blocks (AND/OR/NOT/…, scripted triggers, unknown scopes).</summary>
/// <summary>Note: extra context for the line, e.g. how many years until a year condition becomes true.</summary>
public sealed record ConditionNode(string Text, Truth Result, IReadOnlyList<ConditionNode> Children, string? Note = null);

/// <summary>What the viewer's empire has, from live data. Sets are case-insensitive.</summary>
public sealed record EmpireFacts(IReadOnlySet<string> Techs, IReadOnlySet<string> Flags, IReadOnlySet<string> GlobalFlags,
    IReadOnlySet<string> Perks, IReadOnlySet<string> Traditions, IReadOnlySet<string> Civics, IReadOnlySet<string> Ethics,
    string? Origin, string? Authority, string? CountryType, IReadOnlySet<string> Dlcs, bool IsPlayer,
    int? YearsPassed = null, int? MidGameStart = null, int? EndGameStart = null,
    CountryStanding? Standing = null, IReadOnlySet<string>? Relics = null, IReadOnlySet<string>? FounderTraits = null, int? DaysPassed = null,
    CountryBudget? Budget = null)
{
    /// <summary>Stellaris games start on 2200.01.01.</summary>
    public const int GameStartYear = 2200;

    /// <summary>Whole years since the game start for a save date like "2387.09.17", or null if it can't be read.</summary>
    public static int? YearsSinceStart(string? date) =>
        date is not null && date.Split('.') is { Length: >= 1 } parts && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
            ? year - GameStartYear
            : null;

    /// <summary>Days since the game start (a year has 12 months of 30 days), or null if the date can't be read.</summary>
    public static int? DaysSinceStart(string? date) =>
        date?.Split('.') is { Length: 3 } parts && YearsSinceStart(date) is { } years
        && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var month)
        && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var day)
            ? years * 360 + (month - 1) * 30 + day - 1
            : null;

    // Data received in a session has lost its comparer.
    static Dictionary<string, double> IgnoreCase(IReadOnlyDictionary<string, double> values)
    {
        var copy = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in values) copy[name] = value;
        return copy;
    }

    static HashSet<string> Set(IEnumerable<string>? items) => new(items ?? [], StringComparer.OrdinalIgnoreCase);

    public static EmpireFacts From(SaveCountry c, GameSnapshot s, bool isPlayer) => new(
        Set(c.Techs), Set(c.Flags), Set(s.GlobalFlags), Set(c.Holdings?.Perks), Set(c.Holdings?.Traditions), Set(c.Holdings?.Civics),
        Set(c.Ethics), c.Holdings?.Origin, c.Holdings?.Authority, c.Type, Set(s.Dlcs), isPlayer,
        YearsSinceStart(s.Date), s.Galaxy?.MidGameStart, s.Galaxy?.EndGameStart,
        c.Standing is { } standing ? standing with { Variables = IgnoreCase(standing.Variables) } : null, Set(c.Holdings?.Relics), Set(c.Roster?.FounderTraits), DaysSinceStart(s.Date), c.Budget);
}

/// <summary>
/// Three-valued (Kleene) evaluation of a country trigger block against an empire's facts. Anything it can't decide (scope changes,
/// comparisons, unknown triggers, scripted triggers with parameters) is Unknown. What needs the country's standing (variables, policies,
/// its founder species, …) is only judged when the facts have one and the conditions are about the empire.
/// </summary>
public sealed class ConditionEvaluator(ConditionData data)
{
    public ConditionEvaluator(Func<string, PdxBlock?> scriptedTrigger) : this(new ConditionData(scriptedTrigger)) { }

    // What the entries being judged are about. Basic: only the conditions that need no standing are judged, without asking whose they are.
    enum Scope { Basic, Empire, Species }

    readonly record struct Context(EmpireFacts Facts, Scope Scope, int Depth);

    const int MaxScriptedDepth = 8;

    static readonly HashSet<string> TooltipText = new(StringComparer.OrdinalIgnoreCase) { "fail_text", "success_text", "text" };

    /// <summary>
    /// The root is the implicit AND of all entries. <paramref name="aboutEmpire"/>: whether they are asked of the empire; false for a planet's
    /// or leader's event, where e.g. has_trait means the leader's.
    /// </summary>
    public ConditionNode Evaluate(PdxBlock block, EmpireFacts facts, bool aboutEmpire = true)
    {
        var children = Entries(block, new Context(facts, aboutEmpire && facts.Standing is not null ? Scope.Empire : Scope.Basic, 0));
        return new ConditionNode("All of", And(children.Select(c => c.Result)), children);
    }

    List<ConditionNode> Entries(PdxBlock block, Context c) => Entries(block.Entries, c);

    // One node per entry, except that an if with its else_if and else is one.
    List<ConditionNode> Entries(IReadOnlyList<PdxEntry> entries, Context c)
    {
        var nodes = new List<ConditionNode>();
        for (var i = 0; i < entries.Count; i++)
        {
            if (c.Scope == Scope.Basic || !IsBranch(entries[i], "if"))
            {
                nodes.Add(Entry(entries[i], c));
                continue;
            }
            var branches = new List<PdxEntry> { entries[i] };
            while (i + 1 < entries.Count && IsBranch(entries[i + 1], "else_if")) branches.Add(entries[++i]);
            if (i + 1 < entries.Count && IsBranch(entries[i + 1], "else")) branches.Add(entries[++i]);
            nodes.Add(Branches(branches, c));
        }
        return nodes;
    }

    static bool IsBranch(PdxEntry e, string key) => e.Value is PdxBlock && e.Key.Equals(key, StringComparison.OrdinalIgnoreCase);

    static bool IsLimit(PdxEntry e) => IsBranch(e, "limit");

    // The first branch whose limit holds decides; without one (and without an else) nothing is asked. While a limit is undecided, every
    // branch that may still be the one has to give the same answer.
    ConditionNode Branches(List<PdxEntry> branches, Context c)
    {
        var nodes = new List<ConditionNode>();
        var possible = new List<Truth>();
        var decided = false;
        foreach (var branch in branches)
        {
            var body = (PdxBlock)branch.Value;
            var limits = body.Entries.Where(IsLimit).Select(l =>
            {
                var inner = Entries((PdxBlock)l.Value, c);
                return new ConditionNode(l.Key, And(inner.Select(x => x.Result)), inner);
            }).ToList();
            var contents = Entries(body.Entries.Where(e => !IsLimit(e)).ToList(), c);
            var result = And(contents.Select(x => x.Result));
            var isElse = IsBranch(branch, "else");
            if (limits.Count == 0 && IsBranch(branch, "if") || limits.Count > 0 && isElse
                || body.Entries.Any(e => IsBranch(e, "else") || IsBranch(e, "else_if")))
                return Unusual(branches);
            // An else_if without a limit may or may not be asked.
            var holds = isElse ? Truth.True : limits.Count == 0 ? Truth.Unknown : And(limits.Select(l => l.Result));
            var applies = !decided && holds != Truth.False;
            if (applies) possible.Add(result);
            decided |= holds == Truth.True;
            nodes.Add(new ConditionNode(branch.Key, result, [.. limits, .. contents], applies ? null : "doesn't apply"));
        }
        if (!decided) possible.Add(Truth.True);
        var answer = possible.Distinct().Count() == 1 ? possible[0] : Truth.Unknown;
        return nodes.Count == 1 ? nodes[0] with { Result = answer } : Chain(answer, nodes);
    }

    static ConditionNode Chain(Truth answer, IReadOnlyList<ConditionNode> branches) =>
        new(string.Join(" / ", branches.Select(n => n.Text)), answer, branches);

    // An if without a limit, an else with one, or an else inside the if: what the game makes of it isn't known.
    static ConditionNode Unusual(List<PdxEntry> branches)
    {
        var nodes = branches.Select(b => new ConditionNode(b.Key, Truth.Unknown, UnknownEntries((PdxBlock)b.Value))).ToList();
        return nodes.Count == 1 ? nodes[0] : Chain(Truth.Unknown, nodes);
    }

    ConditionNode Entry(PdxEntry e, Context c)
    {
        if (e.Value is PdxBlock b) return Block(e.Key, b, c);
        var value = (string)e.Value;
        var text = $"{e.Key} {e.Op} {value}";
        var result = Leaf(e.Key, e.Op, value, c, out var children, out var note);
        return new ConditionNode(text, result, children, note);
    }

    ConditionNode Block(string key, PdxBlock b, Context context)
    {
        // "founder_species?" means the founder species, if there is one.
        switch (key.TrimEnd('?').ToLowerInvariant())
        {
            case "founder_species" or "owner_species" when context.Scope == Scope.Empire:
            {
                var c = Entries(b, context with { Scope = Scope.Species });
                return new ConditionNode(key, And(c.Select(x => x.Result)), c);
            }
            case "check_variable" when context.Scope == Scope.Empire && Variable(b, context.Facts) is { } variable:
                return variable;
            case "resource_expenses_compare" when context.Scope == Scope.Empire && Spending(b, context.Facts) is { } spending:
                return spending;
            case "and":
            case "hidden_trigger":
            {
                var c = Entries(b, context);
                return new ConditionNode(key, And(c.Select(x => x.Result)), c);
            }
            case "or":
            {
                var c = Entries(b, context);
                return new ConditionNode(key, Or(c.Select(x => x.Result)), c);
            }
            case "not":
            case "nor":
            {
                var c = Entries(b, context);
                return new ConditionNode(key, Not(Or(c.Select(x => x.Result))), c);
            }
            case "nand":
            {
                var c = Entries(b, context);
                return new ConditionNode(key, Not(And(c.Select(x => x.Result))), c);
            }
            case "custom_tooltip":
            {
                var c = Entries(b.Entries.Where(x => !TooltipText.Contains(x.Key)).ToList(), context);
                return new ConditionNode(key, c.Count == 0 ? Truth.Unknown : And(c.Select(x => x.Result)), c);
            }
            default:
                // A scope change (or anything else we don't model): its contents aren't about this empire, so they are shown, not judged.
                return new ConditionNode(key, Truth.Unknown, UnknownEntries(b));
        }
    }

    static List<ConditionNode> UnknownEntries(PdxBlock b) =>
        b.Entries.Select(e => e.Value is PdxBlock inner
            ? new ConditionNode(e.Key, Truth.Unknown, UnknownEntries(inner))
            : new ConditionNode($"{e.Key} {e.Op} {e.Value}", Truth.Unknown, [])).ToList();

    Truth Leaf(string key, string op, string written, Context c, out IReadOnlyList<ConditionNode> children, out string? note)
    {
        children = [];
        note = null;
        var f = c.Facts;
        var v = new Operand(c.Scope == Scope.Basic ? written : Constant(written));
        var trigger = key.ToLowerInvariant();
        if (YearValue(trigger, f) is { } year)
        {
            if (f.YearsPassed is not int passed || Number(v.Text) is not { } n) return Truth.Unknown;
            var result = Compare(year, op, n);
            note = YearNote(year, op, n, result, passed);
            return result;
        }
        if (c.Scope == Scope.Empire && Count(trigger, f) is { } count)
        {
            if (trigger == "num_ascension_perks") note = Now(count);
            return Number(v.Text) is { } n ? Compare(count, op, n) : Truth.Unknown;
        }
        if (op != "=") return Truth.Unknown;

        var answer = Anywhere(trigger, v, f)
            ?? c.Scope switch
            {
                Scope.Species => OfFounder(trigger, v, f),
                Scope.Empire => OfStanding(trigger, v, f, f.Standing!) ?? OfCountry(trigger, v, f),
                _ => OfCountry(trigger, v, f),
            };
        if (answer is { } known) return known;

        // A technology can be researched when its own conditions hold; a scripted trigger called as "name = yes/no" is judged by its body.
        var body = c.Scope == Scope.Empire && trigger == "can_research_technology" ? data.TechPotential?.Invoke(v.Text)
            : v.Yes || v.No ? data.ScriptedTrigger(key) : null;
        if (body is null || c.Depth >= MaxScriptedDepth || HasParameter(body)) return Truth.Unknown;
        var inner = Entries(body, c with { Depth = c.Depth + 1 });
        children = inner;
        var holds = And(inner.Select(x => x.Result));
        return v.No ? Not(holds) : holds;
    }

    // What is on the right of a condition.
    readonly record struct Operand(string Text)
    {
        public bool Yes => Is("yes");
        public bool No => Is("no");

        public bool Is(string? other) => Text.Equals(other, StringComparison.OrdinalIgnoreCase);

        public Truth Flag(bool state) => Yes ? Of(state) : No ? Of(!state) : Truth.Unknown;

        // A value that is a script variable (@x), a scope reference (event_target:x, root) or a parameter ($X$) can't be judged.
        public Truth Key(bool state) => Yes || No || Text.StartsWith('@') || Text.Contains('$') || Text.Contains(':') ? Truth.Unknown : Of(state);

        public Truth In(IReadOnlySet<string>? set) => Key(set?.Contains(Text) == true);

        public Truth In(IReadOnlyList<string> list) => Key(list.Contains(Text, StringComparer.OrdinalIgnoreCase));
    }

    // The same whatever it is asked of.
    static Truth? Anywhere(string trigger, Operand v, EmpireFacts f) => trigger switch
    {
        "always" => v.Flag(true),
        "has_global_flag" => v.In(f.GlobalFlags),
        "host_has_dlc" => v.In(f.Dlcs),
        _ => null,
    };

    static Truth? OfCountry(string trigger, Operand v, EmpireFacts f)
    {
        bool Type(string type) => type.Equals(f.CountryType, StringComparison.OrdinalIgnoreCase);
        bool Authority(string authority) => authority.Equals(f.Authority, StringComparison.OrdinalIgnoreCase);
        return trigger switch
        {
            "has_technology" => v.In(f.Techs),
            "has_country_flag" => v.In(f.Flags),
            "has_ascension_perk" => v.In(f.Perks),
            "has_tradition" => v.In(f.Traditions),
            "has_ethic" => v.In(f.Ethics),
            "has_civic" or "has_valid_civic" => v.In(f.Civics),
            "has_origin" => v.Key(v.Is(f.Origin)),
            "has_authority" => v.Key(v.Is(f.Authority)),
            "is_country_type" => v.Key(v.Is(f.CountryType)),
            "is_fallen_empire" => v.Flag(Type("fallen_empire") || Type("awakened_fallen_empire")),
            "is_regular_empire" => v.Flag(Type("default")),
            "is_machine_empire" => v.Flag(Authority("auth_machine_intelligence")),
            "is_hive_empire" => v.Flag(Authority("auth_hive_mind")),
            "is_gestalt" => v.Flag(Authority("auth_machine_intelligence") || Authority("auth_hive_mind")),
            "is_ai" => v.Flag(!f.IsPlayer),
            _ => null,
        };
    }

    Truth? OfStanding(string trigger, Operand v, EmpireFacts f, CountryStanding s) => trigger switch
    {
        "exists" when v.Is("this") || v.Is("root") => Truth.True,
        "exists" when v.Is("federation") => Of(s.InFederation),
        "exists" when v.Is("overlord") => Of(s.IsSubject),
        "uses_ship_category" => s.GraphicalCulture is not null && data.ShipCategories?.GetValueOrDefault(s.GraphicalCulture) is { } kinds
            ? v.In(kinds) : Truth.Unknown,
        "is_nomadic" => v.Flag(s.IsNomadic),
        "has_trait" => OfFounder(trigger, v, f),
        "is_variable_set" => IsVariableName(v.Text) ? Of(s.Variables.ContainsKey(v.Text)) : Truth.Unknown,
        "has_policy_flag" => v.In(s.PolicyFlags),
        "has_relic" => v.In(f.Relics),
        "has_crisis_level" => v.In(s.CrisisLevels),
        "is_subject" => v.Flag(s.IsSubject),
        "is_overlord" => v.Flag(s.HasSubjects),
        "is_galactic_custodian" => v.Flag(s.IsCustodian),
        "is_galactic_emperor" => v.Flag(s.IsEmperor),
        "has_megastructure" => v.In(s.Megastructures),
        "is_pirate" => v.Flag("pirate".Equals(f.CountryType, StringComparison.OrdinalIgnoreCase)),
        "is_primitive" => v.Flag("primitive".Equals(f.CountryType, StringComparison.OrdinalIgnoreCase)),
        _ => null,
    };

    // Asked of the founder species. Without its class it could not be read from the save.
    Truth? OfFounder(string trigger, Operand v, EmpireFacts f)
    {
        if (trigger is not ("has_trait" or "is_species_class" or "is_archetype")) return null;
        if (f.Standing!.FounderClass is not { } speciesClass) return Truth.Unknown;
        return trigger switch
        {
            "has_trait" => v.In(f.FounderTraits),
            "is_species_class" => v.Key(v.Is(speciesClass)),
            _ => data.Archetypes?.GetValueOrDefault(speciesClass) is { } archetype ? v.Key(v.Is(archetype)) : Truth.Unknown,
        };
    }

    // check_variable = { which = name  value >= 2 }: the operator is on the value, which may be a constant or another variable.
    // Null when it is about something else (from.name) or written differently.
    ConditionNode? Variable(PdxBlock b, EmpireFacts f)
    {
        if (b.Entries.Count != 2 || b.GetString("which") is not { } name || !IsVariableName(name)
            || b.Entries.FirstOrDefault(e => e.Key.Equals("value", StringComparison.OrdinalIgnoreCase)) is not { Value: string value } entry) return null;
        var text = $"check_variable = {{ which = {name} value {entry.Op} {value} }}";
        var variables = f.Standing!.Variables;
        if (!variables.TryGetValue(name, out var now)) return new ConditionNode(text, Truth.Unknown, [], "not set yet");
        var target = Number(Constant(value)) ?? (variables.TryGetValue(value, out var other) ? other : null);
        return new ConditionNode(text, target is { } t ? Compare(now, entry.Op, t) : Truth.Unknown, [], Now(now));
    }

    // resource_expenses_compare = { resource = food  value > 0 }. Only whether anything is spent is answered: the game's own total may
    // count some lines differently, monthly trades among them.
    static ConditionNode? Spending(PdxBlock b, EmpireFacts f)
    {
        if (f.Budget is not { } budget || b.Entries.Count != 2 || b.GetString("resource") is not { } resource
            || b.Entries.FirstOrDefault(e => e.Key.Equals("value", StringComparison.OrdinalIgnoreCase)) is not { Value: string value } entry
            || Number(value) != 0) return null;
        var lines = budget.Expenses.Where(l => l.Amount != 0 && l.Resource.Equals(resource, StringComparison.OrdinalIgnoreCase)).ToList();
        if (lines.Count > 0 && lines.All(l => l.Category == "monthly_trades")) return null;
        return new ConditionNode($"resource_expenses_compare = {{ resource = {resource} value {entry.Op} {value} }}",
            Compare(lines.Count > 0 ? 1 : 0, entry.Op, 0), []);
    }

    static bool IsVariableName(string name) => name.Length > 0 && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_');

    static string Now(double value) => "now " + value.ToString("0.###", CultureInfo.InvariantCulture);

    static double? Number(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;

    // The value of a script constant (@name); anything else, and a constant that isn't known, as written.
    string Constant(string value)
    {
        for (var hop = 0; hop < 5 && value.StartsWith('@') && data.Constants?.TryGetValue(value[1..], out var next) == true; hop++) value = next!;
        return value;
    }

    static double? Count(string trigger, EmpireFacts f) => trigger switch
    {
        "num_ascension_perks" => f.Perks.Count,
        "days_passed" => f.DaysPassed,
        _ => null,
    };

    // years_passed counts from the game start; the mid/end game variants from the galaxy setup's start year (negative before it).
    static int? YearValue(string trigger, EmpireFacts f) => trigger switch
    {
        "years_passed" => f.YearsPassed,
        "mid_game_years_passed" => f.YearsPassed - f.MidGameStart,
        "end_game_years_passed" => f.YearsPassed - f.EndGameStart,
        _ => null,
    };

    /// <summary>
    /// "now 87 · true in 13 years (2400)" for a condition that time will make true, "now 187 · no longer possible" for one it never
    /// will again (time only moves forward), and just "now N" when it already holds.
    /// </summary>
    public static string YearNote(int value, string op, double target, Truth result, int yearsPassed)
    {
        var now = "now " + value.ToString(CultureInfo.InvariantCulture);
        if (result == Truth.True) return now;
        int? wait = op switch
        {
            ">=" or "=" or "==" => (int)Math.Ceiling(target) - value,
            ">" => (int)Math.Floor(target) + 1 - value,
            _ => null,
        };
        if (wait is int w && w > 0)
        {
            var year = EmpireFacts.GameStartYear + yearsPassed + w;
            return $"{now} · true in {w} year{(w == 1 ? "" : "s")} ({year.ToString(CultureInfo.InvariantCulture)})";
        }
        return $"{now} · no longer possible";
    }

    static Truth Compare(double a, string op, double b) => op switch
    {
        "=" or "==" => Of(a == b),
        ">" => Of(a > b),
        ">=" => Of(a >= b),
        "<" => Of(a < b),
        "<=" => Of(a <= b),
        "!=" => Of(a != b),
        _ => Truth.Unknown,
    };

    static bool HasParameter(PdxBlock b) =>
        b.Entries.Any(e => e.Key.Contains('$') || e.Value is string s && s.Contains('$') || e.Value is PdxBlock inner && HasParameter(inner))
        || b.Items.Any(i => i is string s && s.Contains('$') || i is PdxBlock inner && HasParameter(inner));

    static Truth Of(bool b) => b ? Truth.True : Truth.False;

    static Truth Not(Truth t) => t switch { Truth.True => Truth.False, Truth.False => Truth.True, _ => Truth.Unknown };

    static Truth And(IEnumerable<Truth> items)
    {
        var unknown = false;
        foreach (var t in items)
        {
            if (t == Truth.False) return Truth.False;
            if (t == Truth.Unknown) unknown = true;
        }
        return unknown ? Truth.Unknown : Truth.True;
    }

    static Truth Or(IEnumerable<Truth> items)
    {
        var unknown = false;
        foreach (var t in items)
        {
            if (t == Truth.True) return Truth.True;
            if (t == Truth.Unknown) unknown = true;
        }
        return unknown ? Truth.Unknown : Truth.False;
    }
}
