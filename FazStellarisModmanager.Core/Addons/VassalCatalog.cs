using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// What the Vassal Terms addon reads from the current list: Overlord's agreement terms and their values, the presets (subject types), the
/// resource groups (Contribution values) with each preset's effective range, the subject icon sprites and the strategic resources. Built from
/// the base game and the list's mods in load order, never from Faz Addons itself. What <see cref="VassalValidator"/> errors depend on comes
/// from the mod files alone; names and descriptions come from the localisation. Immutable apart from the memo of loaded icons;
/// <see cref="LoadIcons"/> returns a copy that loads icons.
/// </summary>
public sealed class VassalCatalog
{
    public const string TermsFolder = "common/agreement_terms";
    public const string TermValuesFolder = "common/agreement_term_values";
    public const string PresetsFolder = "common/agreement_presets";
    public const string SpecialistsFolder = "common/specialist_subject_types";
    public const string PerksFolder = "common/specialist_subject_perks";

    /// <summary>The Contribution term; its values are the resource groups.</summary>
    public const string ContributionTerm = "resource_subsidies";

    public const string StatusSpritePrefix = "GFX_diplomacy_status_is_";
    public const string SpecialistSpritePrefix = "GFX_diplomacy_specialist_subject_";

    /// <summary>The game's contribution limits and step (AGREEMENT_RESOURCE_SUBSIDIES_* defines and the negotiation slider).</summary>
    public const double MinContribution = -0.75;
    public const double MaxContribution = 0.75;
    public const double ContributionStep = 0.05;

    const string SpecialistNone = "specialist_none";

    // The engine's placeholder in common/specialist_subject_types, which is no specialist.
    const string AnySpecialist = "any";
    const string SpecialistPrefix = "specialist_";

    // A file-local scripted variable in a potential block.
    static readonly Regex Variable = new("@([A-Za-z0-9_]+)", RegexOptions.Compiled);

    static readonly string Lf = ((char)10).ToString();
    static readonly string Crlf = (char)13 + Lf;
    static readonly IReadOnlyDictionary<string, string> NoVariables = new Dictionary<string, string>();

    readonly Dictionary<string, AgreementTermInfo> _terms;
    readonly Dictionary<string, AgreementTermValueInfo> _values;
    readonly Dictionary<string, PresetInfo> _presets;
    readonly Dictionary<string, ResourceGroupInfo> _groups;
    readonly Dictionary<string, SpriteInfo> _sprites;
    readonly HashSet<string> _resources;
    readonly Dictionary<string, SpecialistInfo> _specialists;
    readonly HashSet<string> _perks;
    readonly Func<string, string?>? _loadIcon;
    readonly ConcurrentDictionary<string, Lazy<string?>> _iconUris = new(StringComparer.OrdinalIgnoreCase);

    VassalCatalog(IReadOnlyList<AgreementTermInfo> terms, IReadOnlyList<AgreementTermValueInfo> values, IReadOnlyList<PresetInfo> presets,
        IReadOnlyList<ResourceGroupInfo> groups, IReadOnlyList<SpriteInfo> sprites, IReadOnlyList<string> resources, IReadOnlyList<AgreementFile> files,
        IReadOnlyList<SpecialistInfo> specialists, IReadOnlyList<string> perks)
    {
        Terms = terms;
        TermValues = values;
        Presets = presets;
        Groups = groups;
        Sprites = sprites;
        Resources = resources;
        Files = files;
        Specialists = specialists;
        Perks = perks;
        _terms = terms.ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);
        _values = values.ToDictionary(v => v.Key, StringComparer.OrdinalIgnoreCase);
        _presets = presets.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);
        _groups = groups.ToDictionary(g => g.Key, StringComparer.OrdinalIgnoreCase);
        _sprites = sprites.ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        _resources = new HashSet<string>(resources, StringComparer.OrdinalIgnoreCase);
        _specialists = specialists.ToDictionary(s => s.Key, StringComparer.OrdinalIgnoreCase);
        _perks = new HashSet<string>(perks, StringComparer.OrdinalIgnoreCase);
    }

    // A copy with an icon loader; everything else is shared.
    VassalCatalog(VassalCatalog from, Func<string, string?> loadIcon)
    {
        Terms = from.Terms;
        TermValues = from.TermValues;
        Presets = from.Presets;
        Groups = from.Groups;
        Sprites = from.Sprites;
        Resources = from.Resources;
        Files = from.Files;
        Specialists = from.Specialists;
        Perks = from.Perks;
        _terms = from._terms;
        _values = from._values;
        _presets = from._presets;
        _groups = from._groups;
        _sprites = from._sprites;
        _resources = from._resources;
        _specialists = from._specialists;
        _perks = from._perks;
        _loadIcon = loadIcon;
    }

    public static VassalCatalog Empty { get; } = new([], [], [], [], [], [], [], [], []);

    /// <summary>Every agreement term, in load order (each where its key was first defined).</summary>
    public IReadOnlyList<AgreementTermInfo> Terms { get; }

    /// <summary>Every agreement term value, in load order; each term's own are in <see cref="AgreementTermInfo.Values"/>.</summary>
    public IReadOnlyList<AgreementTermValueInfo> TermValues { get; }

    /// <summary>Every preset, in load order, hidden ones and AI variants included (see <see cref="PresetInfo.Shown"/>).</summary>
    public IReadOnlyList<PresetInfo> Presets { get; }

    /// <summary>The resource groups: the values of <see cref="ContributionTerm"/>, in load order.</summary>
    public IReadOnlyList<ResourceGroupInfo> Groups { get; }

    /// <summary>The subject icon sprites (GFX_diplomacy_status_is_* and GFX_diplomacy_specialist_subject_*), sorted by name.</summary>
    public IReadOnlyList<SpriteInfo> Sprites { get; }

    /// <summary>The keys of the strategic resources, in the order the game loads their (last) definitions.</summary>
    public IReadOnlyList<string> Resources { get; }

    /// <summary>The winning common/agreement_term_values files, then the winning common/agreement_presets files, each in load order.</summary>
    public IReadOnlyList<AgreementFile> Files { get; }

    /// <summary>The specialist subject types (Bulwark and the like), in load order; the engine's "any" is left out.</summary>
    public IReadOnlyList<SpecialistInfo> Specialists { get; }

    /// <summary>The keys of the specialist perks, in load order.</summary>
    public IReadOnlyList<string> Perks { get; }

    public AgreementTermInfo? FindTerm(string key) => _terms.GetValueOrDefault(key);

    public AgreementTermValueInfo? FindTermValue(string key) => _values.GetValueOrDefault(key);

    public PresetInfo? FindPreset(string key) => _presets.GetValueOrDefault(key);

    public ResourceGroupInfo? FindGroup(string key) => _groups.GetValueOrDefault(key);

    public SpecialistInfo? FindSpecialist(string key) => _specialists.GetValueOrDefault(key);

    public bool HasPerk(string key) => _perks.Contains(key);

    /// <summary>One of the <see cref="Sprites"/>; null for any other sprite.</summary>
    public SpriteInfo? FindSprite(string name) => _sprites.GetValueOrDefault(name);

    public bool HasResource(string key) => _resources.Contains(key);

    /// <summary>
    /// Reads <paramref name="sources"/> (base game first, then mods in load order). Per file path the last source wins; the winning files load
    /// in file-name order and a later definition of a key wins. Names come from <paramref name="loc"/>, else the key. Sprites come from
    /// <paramref name="sprites"/> when given, else from the sources' interface files. Unreadable files are skipped with a warning.
    /// </summary>
    public static VassalCatalog Build(IReadOnlyList<ContentSource> sources, Localisation? loc = null, ICollection<string>? warnings = null,
        CancellationToken ct = default, SpriteIndex? sprites = null)
    {
        warnings ??= new List<string>();
        string Name(string key) => loc?.Get(key) is { Length: > 0 } name ? name : key;
        string Text(string key) => loc?.Get(key) ?? "";

        // Global scripted variables are read only once a value needs them.
        Dictionary<string, string>? globals = null;
        string? Resolve(string? raw, Dictionary<string, string> locals)
        {
            if (raw is null || !raw.StartsWith('@')) return raw;
            var local = ScriptedVariables.Resolve(raw, locals, NoVariables);
            return local.StartsWith('@') && !local.StartsWith("@[", StringComparison.Ordinal)
                ? ScriptedVariables.Resolve(local, locals, globals ??= MarketCatalog.ReadGlobals(sources, warnings, ct))
                : local;
        }
        double? Number(string? raw, Dictionary<string, string> locals) => Double(Resolve(raw, locals));

        var files = new List<AgreementFile>();
        var termDefinitions = Read(sources, TermsFolder, null, warnings, ct);
        var valueDefinitions = Read(sources, TermValuesFolder, files, warnings, ct);
        var presetDefinitions = Read(sources, PresetsFolder, files, warnings, ct);
        var specialistDefinitions = Read(sources, SpecialistsFolder, null, warnings, ct);
        var perkDefinitions = Read(sources, PerksFolder, null, warnings, ct);
        var valueDefinitionsByKey = valueDefinitions.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);

        var values = valueDefinitions
            .Select(d => new AgreementTermValueInfo(d.Key, Name(d.Key), d.Block.GetString("term"), NamesPreset(d.Block.GetBlock("potential")))
            {
                NotAllowedFor = ExcludedPresets(d.Block.GetBlock("possible")),
            })
            .ToList();
        var terms = termDefinitions
            .Select(d => new AgreementTermInfo(d.Key, Name(d.Key), d.Block.GetString("term_type"), IsYes(d.Block.GetString("hidden")),
                values.Where(v => string.Equals(v.Term, d.Key, StringComparison.OrdinalIgnoreCase)).ToList()))
            .ToList();

        var groups = valueDefinitions
            .Where(d => string.Equals(d.Block.GetString("term"), ContributionTerm, StringComparison.OrdinalIgnoreCase))
            .Select(d => Group(d, Name(d.Key), raw => Number(raw, d.Locals)))
            .ToList();

        // The specialist a preset's specialist_type value turns the subject into; null for none and for a value no file defines.
        string? SpecialistOf(string? value) =>
            value is not null && valueDefinitionsByKey.TryGetValue(value, out var def)
                ? def.Block.GetBlock("activate_effect")?.GetString("convert_to_specialist") ?? def.Key
                : null;

        var presets = presetDefinitions.Select(d =>
        {
            var block = d.Block;
            var termData = block.GetBlock("term_data");
            var discrete = (termData?.GetBlock("discrete_terms")?.Items ?? []).OfType<PdxBlock>()
                .Select(b => (Key: b.GetString("key"), Value: b.GetString("value")))
                .Where(t => t.Key is not null && t.Value is not null)
                .Select(t => new PresetTerm(t.Key!, t.Value!))
                .ToList();
            var resource = (termData?.GetBlock("resource_terms")?.Items ?? []).OfType<PdxBlock>()
                .Select(b => (Key: b.GetString("key"), Value: Number(b.GetString("value"), d.Locals)))
                .Where(t => t.Key is not null && t.Value is not null)
                .Select(t => new PresetResourceTerm(t.Key!, t.Value!.Value))
                .ToList();
            var specialist = block.GetString("specialist_type")
                ?? discrete.LastOrDefault(t => t.Key.Equals("specialist_type", StringComparison.OrdinalIgnoreCase))?.Value;
            if (string.Equals(specialist, SpecialistNone, StringComparison.OrdinalIgnoreCase)) specialist = null;
            var specialistKey = SpecialistOf(specialist);
            var icon = block.GetString("icon")
                ?? (specialist is not null && specialist.StartsWith(SpecialistPrefix, StringComparison.OrdinalIgnoreCase)
                    ? SpecialistSpritePrefix + specialist[SpecialistPrefix.Length..]
                    : null);
            return new PresetInfo(
                d.Key, Name(d.Key), Text(d.Key + "_desc"), Text(d.Key + "_flavor_desc"),
                icon, IsYes(block.GetString("hidden")), block.GetString("parent"),
                !string.Equals(block.GetString("should_ai_use_for_proposals"), "no", StringComparison.OrdinalIgnoreCase),
                specialist, discrete, resource,
                Int(Number(block.GetBlock("overlord_weight")?.GetString("base"), d.Locals)),
                Int(Number(block.GetBlock("subject_weight")?.GetString("base"), d.Locals)),
                d.Potential, d.File.SourceName, d.File.Path, specialistKey);
        }).ToList();

        sprites ??= SpriteIndex.Build(sources, warnings, ct);
        var subjectSprites = sprites.All
            .Where(s => s.Name.StartsWith(StatusSpritePrefix, StringComparison.OrdinalIgnoreCase)
                || s.Name.StartsWith(SpecialistSpritePrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var specialists = specialistDefinitions
            .Where(d => !d.Key.Equals(AnySpecialist, StringComparison.OrdinalIgnoreCase))
            .Select(d => Specialist(d, Name(d.Key), raw => Number(raw, d.Locals)))
            .ToList();

        return new VassalCatalog(terms, values, presets, groups, subjectSprites, ReadResources(sources, warnings, ct), files,
            specialists, perkDefinitions.Select(d => d.Key).ToList());
    }

    /// <summary>
    /// A copy that loads icons on request (see <see cref="IconUri"/>) from <paramref name="sources"/>, which must stay open meanwhile: once
    /// they are disposed, icons not loaded yet come back null.
    /// </summary>
    public VassalCatalog LoadIcons(IReadOnlyList<ContentSource> sources, IconCache icons) =>
        new(this, name => _sprites.TryGetValue(name, out var s)
            ? icons.DataUri(sources, new IconRef(s.TextureFile, Math.Clamp(s.DefaultFrame ?? 1, 1, s.Frames), s.Frames))
            : null);

    /// <summary>
    /// PNG data URI of one of the <see cref="Sprites"/>, or null (unknown, undecodable, or a catalog without <see cref="LoadIcons"/>). Kept once
    /// loaded; the first call per sprite does IO, so never call it on the UI thread (see <see cref="IconUriAsync"/>).
    /// </summary>
    public string? IconUri(string sprite) =>
        _loadIcon is { } load && _sprites.TryGetValue(sprite, out var info)
            ? _iconUris.GetOrAdd(info.Name, n => new Lazy<string?>(() => load(n))).Value
            : null;

    /// <summary><see cref="IconUri"/> on the thread pool; completes at once when the icon was loaded before.</summary>
    public Task<string?> IconUriAsync(string sprite) =>
        _iconUris.TryGetValue(sprite, out var icon) && icon.IsValueCreated ? Task.FromResult(icon.Value) : Task.Run(() => IconUri(sprite));

    // One definition: its last block, the variables of its file, its potential's raw text (variables inlined) and its file.
    sealed record Definition(string Key, PdxBlock Block, Dictionary<string, string> Locals, string? Potential, AgreementFile File);

    // The definitions of a folder's winning files, each where its key was first defined, the last one winning; the files are added to
    // <paramref name="files"/> when given.
    static List<Definition> Read(IReadOnlyList<ContentSource> sources, string folder, List<AgreementFile>? files, ICollection<string> warnings,
        CancellationToken ct)
    {
        var definitions = new Dictionary<string, Definition>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var (source, rel) in MarketCatalog.Winners(sources, folder))
        {
            ct.ThrowIfCancellationRequested();
            byte[] bytes;
            try { bytes = MarketCatalog.ReadBytes(source, rel); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ObjectDisposedException)
            {
                warnings.Add($"{source.Name}: {rel}: {ex.Message}");
                continue;
            }
            var text = MarketCatalog.Decode(bytes);
            var locals = ScriptedVariables.Parse(text);
            var blocks = ParadoxScriptParser.Parse(text).Entries.Where(e => e.Value is PdxBlock && !e.Key.StartsWith('@')).ToList();
            var file = new AgreementFile(rel, source.Name, bytes, blocks.Select(e => e.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            files?.Add(file);
            var potentials = text.Contains("potential", StringComparison.OrdinalIgnoreCase)
                ? ScriptTextEditor.InnerBlockTexts(text, "potential")
                : new Dictionary<string, string>();
            foreach (var e in blocks)
            {
                if (!definitions.ContainsKey(e.Key)) order.Add(e.Key);
                var potential = potentials.TryGetValue(e.Key, out var raw) ? Inline(raw, locals) : null;
                definitions[e.Key] = new Definition(e.Key, (PdxBlock)e.Value, locals, potential, file);
            }
        }
        return order.Select(k => definitions[k]).ToList();
    }

    // The raw potential text with LF line endings and the file's variables replaced by their values; other @names (global variables, which
    // work in any file, or unknown ones) stay as written.
    static string Inline(string raw, Dictionary<string, string> locals) =>
        Variable.Replace(raw.Replace(Crlf, Lf), m => locals.ContainsKey(m.Groups[1].Value) ? ScriptedVariables.Resolve(m.Value, locals, NoVariables) : m.Value);

    // The levels are the nameless blocks of "levels"; each says the experience needed to leave it.
    static SpecialistInfo Specialist(Definition d, string name, Func<string?, double?> number)
    {
        var levels = d.Block.GetBlock("levels")?.Items.OfType<PdxBlock>().ToList() ?? [];
        return new SpecialistInfo(d.Key, name, d.Block.GetString("icon"), d.Block.GetString("icon_large"), d.Block.GetString("preferred_ethic"),
            levels.Count, levels.Select(l => number(l.GetString("experience_needed_for_next_level"))).ToList());
    }

    static ResourceGroupInfo Group(Definition d, string name, Func<string?, double?> number)
    {
        var block = d.Block;
        var resources = block.GetBlock("resources")?.StringItems.ToList() ?? (block.GetString("resource") is { } one ? [one] : []);
        var min = RangeSide.Read(block.GetBlock("resource_min"), MinContribution, number);
        var max = RangeSide.Read(block.GetBlock("resource_max"), MaxContribution, number);

        var named = min.Modifiers.Concat(max.Modifiers).SelectMany(m => m.Presets).Distinct(StringComparer.OrdinalIgnoreCase);
        var ranges = new Dictionary<string, GroupRangeInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var preset in named) ranges[preset] = Evaluate(min, max, preset);

        // The ranges at levels II and III of the presets with tier modifiers.
        var tiers = new Dictionary<string, IReadOnlyList<GroupRangeInfo>>(StringComparer.OrdinalIgnoreCase);
        foreach (var preset in min.Modifiers.Concat(max.Modifiers).Where(m => m.Tiers is not null).SelectMany(m => m.Presets).Distinct(StringComparer.OrdinalIgnoreCase))
            tiers[preset] = [Evaluate(min, max, preset, 2), Evaluate(min, max, preset, 3)];

        return new ResourceGroupInfo(d.Key, name, resources,
            number(block.GetString("subsidy_multiplier")), number(block.GetString("subsidy_monthly_multiplier")),
            d.Potential, NamesPreset(block.GetBlock("potential")),
            min.Base, max.Base, Evaluate(min, max, null), ranges, d.File.SourceName, d.File.Path, tiers);
    }

    static GroupRangeInfo Evaluate(RangeSide min, RangeSide max, string? preset, int level = 1)
    {
        var tiered = false;
        var low = min.Apply(preset, level, ref tiered);
        var high = max.Apply(preset, level, ref tiered);
        return new GroupRangeInfo(low, high, tiered);
    }

    // One modifier of resource_min or resource_max: its value changes in order (set, add or factor; a null value isn't a number), and the
    // presets it names. Plain: its only condition is "agreement_preset = P" or an OR of those, so it applies to exactly those presets.
    // Unconditional: it has no condition, so it applies to every preset. Otherwise it applies only under other conditions too (such as the
    // specialist tier): it marks the range of each preset it names as tiered, or every range when it names none. A tier modifier is plain
    // except for "specialist_tier = N" (and has_active_specialization = <any>): it names its presets, applies at level N only and marks them
    // tiered.
    sealed record RangeModifier(IReadOnlyList<(string Op, double? Value)> Changes, IReadOnlyList<string> Presets, bool Plain, bool Unconditional, IReadOnlyList<int>? Tiers = null);

    // The base of resource_min or resource_max (the game's limit when absent or not a number) and its modifiers in order.
    sealed record RangeSide(double Base, IReadOnlyList<RangeModifier> Modifiers)
    {
        static readonly string[] Operations = ["set", "add", "factor"];

        public static RangeSide Read(PdxBlock? block, double limit, Func<string?, double?> number)
        {
            if (block is null) return new RangeSide(limit, []);
            var modifiers = new List<RangeModifier>();
            foreach (var e in block.Entries)
            {
                if (e.Value is not PdxBlock m || !e.Key.Equals("modifier", StringComparison.OrdinalIgnoreCase)) continue;
                var changes = m.Entries
                    .Where(c => c.Value is string && Operations.Contains(c.Key, StringComparer.OrdinalIgnoreCase))
                    .Select(c => (c.Key.ToLowerInvariant(), number((string)c.Value)))
                    .ToList();
                var conditions = m.Entries.Where(c => !(c.Value is string && Operations.Contains(c.Key, StringComparer.OrdinalIgnoreCase))).ToList();
                if (conditions.Count == 0 && m.Items.Count == 0)
                {
                    modifiers.Add(new RangeModifier(changes, [], Plain: false, Unconditional: true));
                    continue;
                }
                if (TierPresets(m, conditions) is { } tiered)
                {
                    modifiers.Add(new RangeModifier(changes, tiered.Presets, Plain: true, Unconditional: false, Tiers: tiered.Tiers));
                    continue;
                }
                var plain = m.Items.Count == 0 && conditions.Count == 1 ? PlainPresets(conditions[0]) : null;
                var presets = plain ?? new List<string>();
                if (plain is null) CollectPresets(conditions, m.Items, presets);
                modifiers.Add(new RangeModifier(changes, presets, Plain: plain is not null, Unconditional: false));
            }
            return new RangeSide(number(block.GetString("base")) ?? limit, modifiers);
        }

        // The value for agreements of preset (null: one no modifier names) at specialist level (2 and 3 also apply the modifiers of that tier),
        // in order; the last change that applies wins.
        public double Apply(string? preset, int level, ref bool tiered)
        {
            var value = Base;
            foreach (var m in Modifiers)
            {
                var named = preset is not null && m.Presets.Contains(preset, StringComparer.OrdinalIgnoreCase);
                if (m.Tiers is { } tiers)
                {
                    if (named) tiered = true;
                    if (!named || level < 2 || !tiers.Contains(level)) continue;
                }
                else if (!m.Plain && !m.Unconditional)
                {
                    if (named || m.Presets.Count == 0) tiered = true;
                    continue;
                }
                if (m.Plain && !named) continue;
                foreach (var (op, change) in m.Changes)
                {
                    if (change is not { } v)
                    {
                        tiered = true; // the game's value can't be known here
                        continue;
                    }
                    value = op switch
                    {
                        "add" => Math.Round(value + v, 4),
                        "factor" => Math.Round(value * v, 4),
                        _ => v,
                    };
                }
            }
            return value;
        }

        // A tier condition ("specialist_tier = N", N from 1 on, or an OR of only those) with "agreement_preset = P" or an OR of them, and
        // optionally "has_active_specialization = <any>", gives the tiers and the presets; any other conditions null.
        static (IReadOnlyList<int> Tiers, List<string> Presets)? TierPresets(PdxBlock modifier, List<PdxEntry> conditions)
        {
            if (modifier.Items.Count > 0) return null;
            var tierConditions = conditions.Select(c => (Entry: c, Tiers: TierValues(c))).Where(t => t.Tiers is not null).ToList();
            if (tierConditions.Count != 1) return null;
            var rest = conditions.Where(c => !ReferenceEquals(c, tierConditions[0].Entry)
                && !(c.Value is string && c.Op == "=" && c.Key.Equals("has_active_specialization", StringComparison.OrdinalIgnoreCase))).ToList();
            return rest.Count == 1 && PlainPresets(rest[0]) is { } presets ? (tierConditions[0].Tiers!, presets) : null;
        }

        // The tiers of "specialist_tier = N" or "OR = { specialist_tier = n … }"; null for anything else.
        static List<int>? TierValues(PdxEntry condition)
        {
            if (IsTier(condition, out var one)) return [one];
            if (!condition.Key.Equals("OR", StringComparison.OrdinalIgnoreCase) || condition.Value is not PdxBlock any || any.Items.Count > 0 || any.Entries.Count == 0) return null;
            var tiers = new List<int>();
            foreach (var e in any.Entries)
            {
                if (!IsTier(e, out var n)) return null;
                tiers.Add(n);
            }
            return tiers;
        }

        static bool IsTier(PdxEntry e, out int tier)
        {
            tier = 0;
            return e.Value is string text && e.Op == "=" && e.Key.Equals("specialist_tier", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out tier) && tier >= 1;
        }

        // "agreement_preset = P", or "OR = { agreement_preset = P … }" with nothing else, gives the presets; any other condition null.
        static List<string>? PlainPresets(PdxEntry condition)
        {
            if (IsPreset(condition)) return [(string)condition.Value];
            if (!condition.Key.Equals("OR", StringComparison.OrdinalIgnoreCase) || condition.Value is not PdxBlock any) return null;
            if (any.Items.Count > 0 || any.Entries.Count == 0 || !any.Entries.All(IsPreset)) return null;
            return any.Entries.Select(e => (string)e.Value).ToList();
        }

        static bool IsPreset(PdxEntry e) =>
            e.Value is string && e.Op == "=" && e.Key.Equals("agreement_preset", StringComparison.OrdinalIgnoreCase);

        static void CollectPresets(IEnumerable<PdxEntry> entries, IEnumerable<object> items, List<string> presets)
        {
            foreach (var e in entries)
            {
                if (IsPreset(e)) presets.Add((string)e.Value);
                else if (e.Value is PdxBlock b) CollectPresets(b.Entries, b.Items, presets);
            }
            foreach (var b in items.OfType<PdxBlock>()) CollectPresets(b.Entries, b.Items, presets);
        }
    }

    // A potential that names an agreement preset outside NOT and NOR limits the value to that preset's agreements.
    static bool NamesPreset(PdxBlock? potential)
    {
        if (potential is null) return false;
        foreach (var e in potential.Entries)
        {
            if (e.Value is string && e.Key.Equals("agreement_preset", StringComparison.OrdinalIgnoreCase)) return true;
            if (e.Value is PdxBlock b && !e.Key.Equals("NOT", StringComparison.OrdinalIgnoreCase) && !e.Key.Equals("NOR", StringComparison.OrdinalIgnoreCase)
                && NamesPreset(b)) return true;
        }
        return potential.Items.OfType<PdxBlock>().Any(NamesPreset);
    }

    // The presets a value's possible excludes (see AgreementTermValueInfo.NotAllowedFor): from its top-level entries, "NOT = { agreement_preset
    // = P }" with nothing else, alone or directly in a custom_tooltip, and "NOR = { agreement_preset = P … }" with nothing else; each once.
    static IReadOnlyList<string> ExcludedPresets(PdxBlock? possible)
    {
        if (possible is null) return [];
        var presets = new List<string>();
        foreach (var e in possible.Entries)
        {
            if (e.Value is not PdxBlock block) continue;
            if (Is(e, "custom_tooltip"))
            {
                foreach (var inner in block.Entries.Where(x => Is(x, "NOT")))
                    presets.AddRange(OnlyPresets((PdxBlock)inner.Value, one: true) ?? []);
            }
            else if (Is(e, "NOT") || Is(e, "NOR"))
                presets.AddRange(OnlyPresets(block, one: Is(e, "NOT")) ?? []);
        }
        return presets.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        static bool Is(PdxEntry e, string key) => e.Value is PdxBlock && e.Op == "=" && e.Key.Equals(key, StringComparison.OrdinalIgnoreCase);

        // The presets of a block holding only "agreement_preset = P" entries (exactly one with one); null for anything else.
        static List<string>? OnlyPresets(PdxBlock b, bool one) =>
            b.Items.Count == 0 && b.Entries.Count > 0 && (!one || b.Entries.Count == 1)
            && b.Entries.All(x => x.Value is string && x.Op == "=" && x.Key.Equals("agreement_preset", StringComparison.OrdinalIgnoreCase))
                ? b.Entries.Select(x => (string)x.Value).ToList()
                : null;
    }

    // The keys of the winning common/strategic_resources files' definitions, in the order of their last definitions (as MarketCatalog).
    static List<string> ReadResources(IReadOnlyList<ContentSource> sources, ICollection<string> warnings, CancellationToken ct)
    {
        var order = new List<string>();
        foreach (var (source, rel) in MarketCatalog.Winners(sources, MarketCatalog.ResourcesFolder))
        {
            ct.ThrowIfCancellationRequested();
            if (MarketCatalog.TryRead(source, rel, warnings) is not { } text) continue;
            foreach (var e in ParadoxScriptParser.Parse(text).Entries)
            {
                if (e.Value is not PdxBlock || e.Key.StartsWith('@')) continue;
                order.RemoveAll(k => k.Equals(e.Key, StringComparison.OrdinalIgnoreCase));
                order.Add(e.Key);
            }
        }
        return order;
    }

    static bool IsYes(string? value) => string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);

    static int? Int(double? value) => value is { } d && Math.Abs(d) < int.MaxValue ? (int)Math.Round(d) : null;

    static double? Double(string? raw) =>
        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;
}
