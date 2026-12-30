using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// What the Technologies addon reads from the current list: its techs (whose keys custom techs must not reuse, and which they can require),
/// the tech icons, categories and ethics, the perks, traditions, civics and origins a tech can require, and the modifiers it can give. Built
/// from the base game and the list's mods in load order, never from Faz Addons itself. What <see cref="TechValidator"/> errors depend on
/// (keys and icon file names) comes from the mod files alone; names, ethic icons, the modifier list and the variables are extras that differ
/// per PC or that Apply does without. Immutable apart from the memo of loaded icons; <see cref="LoadIcons"/> returns a copy with icons,
/// <see cref="LoadVariables"/> one with the variables.
/// </summary>
public sealed class TechAddonCatalog
{
    public const string CategoryFolder = "common/technology/category";
    public const string EthicsFolder = "common/ethics";
    public const string EthicIconFolder = "gfx/interface/icons/ethics";
    public const string FanaticPrefix = "ethic_fanatic_";
    public const string AbsolutePrefix = "ethic_absolute_";
    public const string GestaltEthic = "ethic_gestalt_consciousness";
    public const string TraditionFolder = "common/traditions";
    public const string TraditionTreeFolder = "common/tradition_categories";
    public const string CivicFolder = "common/governments/civics";

    // The game's name for the icon of a tradition tree.
    const string TreeSprite = "GFX_tradition_category_icon_";

    // modifiers.log lists one "- key, Category: …" line per modifier after this line.
    const string LogMarker = "Printing Modifier Definitions:";
    static readonly Regex LogLine = new(@"^- ([^\s,]+), Category: (.*)$", RegexOptions.Compiled);

    // Icon names a tech can use unquoted ("icon = <name>").
    static readonly Regex IconName = new("^[A-Za-z0-9_.-]+$", RegexOptions.Compiled);

    readonly Dictionary<string, TechInfo> _techs;
    readonly HashSet<string> _icons;
    readonly Dictionary<string, TechCategoryInfo> _categories;
    readonly Dictionary<string, EthicInfo> _ethics;
    readonly Dictionary<string, ModifierInfo> _modifiers;
    readonly Dictionary<(RequirementKind Kind, string Key), RequirementInfo> _requirements;
    readonly ILookup<RequirementKind, RequirementInfo> _requirementsByKind;
    readonly Dictionary<string, VariableInfo> _variables;
    readonly Func<string, string?>? _loadIcon;
    readonly Func<RequirementInfo, string?>? _loadRequirementIcon;
    readonly ConcurrentDictionary<string, Lazy<string?>> _iconUris = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<RequirementInfo, Lazy<string?>> _requirementIconUris = new();

    TechAddonCatalog(IReadOnlyList<TechInfo> techs, IReadOnlyList<string> icons, IReadOnlyList<TechCategoryInfo> categories,
        IReadOnlyList<EthicInfo> ethics, IReadOnlyList<ModifierInfo> modifiers, bool modifiersFromLog, IReadOnlyList<RequirementInfo> requirements)
    {
        Variables = [];
        Techs = techs;
        Icons = icons;
        Categories = categories;
        Ethics = ethics;
        Modifiers = modifiers;
        ModifiersFromLog = modifiersFromLog;
        _techs = techs.ToDictionary(t => t.Key, StringComparer.OrdinalIgnoreCase);
        _icons = new HashSet<string>(icons, StringComparer.OrdinalIgnoreCase);
        _categories = categories.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase);
        _ethics = ethics.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);
        _modifiers = modifiers.ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);
        _requirements = requirements.ToDictionary(r => (r.Kind, r.Key.ToLowerInvariant()));
        _requirementsByKind = requirements.ToLookup(r => r.Kind);
        _variables = [];
    }

    // A copy with other ethics, variables and icon loaders; everything else is shared.
    TechAddonCatalog(TechAddonCatalog from, IReadOnlyList<EthicInfo> ethics, IReadOnlyList<VariableInfo> variables, Func<string, string?>? loadIcon,
        Func<RequirementInfo, string?>? loadRequirementIcon)
    {
        Techs = from.Techs;
        Icons = from.Icons;
        Categories = from.Categories;
        Ethics = ethics;
        Modifiers = from.Modifiers;
        ModifiersFromLog = from.ModifiersFromLog;
        _techs = from._techs;
        _icons = from._icons;
        _categories = from._categories;
        _ethics = ethics.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);
        _modifiers = from._modifiers;
        _requirements = from._requirements;
        _requirementsByKind = from._requirementsByKind;
        Variables = variables;
        _variables = variables.ToDictionary(v => v.Name, StringComparer.OrdinalIgnoreCase);
        _loadIcon = loadIcon;
        _loadRequirementIcon = loadRequirementIcon;
    }

    public static TechAddonCatalog Empty { get; } = new([], [], [], [], [], false, []);

    /// <summary>Every tech, in load order (each where its key was first defined).</summary>
    public IReadOnlyList<TechInfo> Techs { get; }

    /// <summary>Names of the icons a tech can use: the .dds files directly in gfx/interface/icons/technologies of any source, sorted.</summary>
    public IReadOnlyList<string> Icons { get; }

    /// <summary>The tech categories, in load order.</summary>
    public IReadOnlyList<TechCategoryInfo> Categories { get; }

    /// <summary>The regular ethics and gestalt consciousness (not the fanatic or absolute variants), in load order.</summary>
    public IReadOnlyList<EthicInfo> Ethics { get; }

    /// <summary>The modifiers a tech can give, sorted by key: this PC's modifiers.log when it has one, else every localised modifier name.</summary>
    public IReadOnlyList<ModifierInfo> Modifiers { get; }

    /// <summary>True when <see cref="Modifiers"/> come from modifiers.log (complete, with categories).</summary>
    public bool ModifiersFromLog { get; }

    /// <summary>The variables scripts use, sorted by name (see <see cref="VariableNames.Find"/>); empty until <see cref="LoadVariables"/>.</summary>
    public IReadOnlyList<VariableInfo> Variables { get; }

    /// <summary>The perks, traditions, civics or origins a tech can require, in load order (each where its key was first defined).</summary>
    public IEnumerable<RequirementInfo> Requirements(RequirementKind kind) => _requirementsByKind[kind];

    public TechInfo? FindTech(string key) => _techs.GetValueOrDefault(key);

    public bool HasIcon(string name) => _icons.Contains(name);

    public TechCategoryInfo? FindCategory(string key) => _categories.GetValueOrDefault(key);

    /// <summary>A regular ethic or gestalt consciousness; null for fanatic and absolute variants.</summary>
    public EthicInfo? FindEthic(string key) => _ethics.GetValueOrDefault(key);

    public ModifierInfo? FindModifier(string key) => _modifiers.GetValueOrDefault(key);

    public RequirementInfo? FindRequirement(RequirementKind kind, string key) => _requirements.GetValueOrDefault((kind, key.ToLowerInvariant()));

    public VariableInfo? FindVariable(string name) => _variables.GetValueOrDefault(name);

    /// <summary>Where the game writes its list of modifiers (every modifier of the mod list it last ran with).</summary>
    public static string ModifiersLogPath(string userDir) => Path.Combine(userDir, "logs", "script_documentation", "modifiers.log");

    /// <summary>
    /// Reads <paramref name="sources"/> (base game first, then mods in load order). Per file path the last source wins; the winning files
    /// load in file-name order and a later definition of a key wins. Techs come from common/technology/*.txt (not its subfolders), categories
    /// from common/technology/category, ethics from common/ethics, and what else a tech can require from common/ascension_perks, common/traditions
    /// and common/governments/civics (which has the origins too). Names come from <paramref name="loc"/>, else the key. Modifiers come from
    /// <paramref name="modifiersLogPath"/> when it exists and lists any, else from the localisation's mod_&lt;key&gt; names. Unreadable files are
    /// skipped with a warning.
    /// </summary>
    public static TechAddonCatalog Build(IReadOnlyList<ContentSource> sources, Localisation? loc = null, string? modifiersLogPath = null,
        ICollection<string>? warnings = null, CancellationToken ct = default)
    {
        warnings ??= new List<string>();
        string Name(string key) => loc?.Get(key) is { Length: > 0 } name ? name : key;

        var techs = ReadTechs(sources, Name, warnings, ct);
        var icons = ReadIcons(sources);
        var categories = CommonDefinitions.Load(sources, CategoryFolder, warnings, ct).Keys.Select(k => new TechCategoryInfo(k, Name(k))).ToList();
        var ethics = ReadEthics(CommonDefinitions.Load(sources, EthicsFolder, warnings, ct), Name);
        var (modifiers, fromLog) = ReadModifiers(modifiersLogPath, loc, warnings, ct);
        return new TechAddonCatalog(techs, icons, categories, ethics, modifiers, fromLog, ReadRequirements(sources, loc, warnings, ct));
    }

    /// <summary>A copy with the <see cref="Variables"/> of <paramref name="sources"/>. Reads every script file, so never call it on the UI thread.</summary>
    public TechAddonCatalog LoadVariables(IReadOnlyList<ContentSource> sources, ICollection<string>? warnings = null, CancellationToken ct = default) =>
        new(this, Ethics, VariableNames.Find(sources, warnings ?? new List<string>(), ct), _loadIcon, _loadRequirementIcon);

    /// <summary>
    /// A copy with each ethic's icon (gfx/interface/icons/ethics/&lt;key&gt;.dds, decoded now; null when missing) that loads the icons of techs
    /// and requirements on request (see <see cref="IconUri"/> and <see cref="RequirementIconUriAsync"/>) from <paramref name="sources"/>, which
    /// must stay open meanwhile: once they are disposed, icons not loaded yet come back null. <paramref name="sprites"/> are needed for the
    /// traditions' icons. Does IO, so never call it on the UI thread.
    /// </summary>
    public TechAddonCatalog LoadIcons(IReadOnlyList<ContentSource> sources, IconCache icons, SpriteIndex? sprites = null)
    {
        string? RequirementIcon(RequirementInfo r)
        {
            try
            {
                return IconResolver.ForUnlock(r.Icon, null, IconFolder(r.Kind), r.Key, sprites ?? SpriteIndex.Empty, rel => sources.Any(s => s.Exists(rel))) is { } icon
                    ? icons.DataUri(sources, icon) : null;
            }
            catch (ObjectDisposedException)
            {
                return null;
            }
        }
        return new(this, Ethics.Select(e => e with { IconUri = icons.DataUri(sources, new IconRef($"{EthicIconFolder}/{e.Key}.dds")) }).ToList(), Variables,
            name => icons.DataUri(sources, name), RequirementIcon);
    }

    // Below gfx/interface/icons.
    static string IconFolder(RequirementKind kind) => kind switch
    {
        RequirementKind.Perk => AscensionPerks.Folder,
        RequirementKind.Tradition => "traditions",
        RequirementKind.Civic => "governments/civics",
        _ => "origins",
    };

    /// <summary>
    /// PNG data URI of one of the <see cref="Icons"/>, or null (unknown, undecodable, or a catalog without <see cref="LoadIcons"/>). Kept once
    /// loaded; the first call per icon does IO, so never call it on the UI thread (see <see cref="IconUriAsync"/>).
    /// </summary>
    public string? IconUri(string name) =>
        _loadIcon is { } load && _icons.TryGetValue(name, out var icon)
            ? _iconUris.GetOrAdd(icon, n => new Lazy<string?>(() => load(n))).Value
            : null;

    /// <summary><see cref="IconUri"/> on the thread pool; completes at once when the icon was loaded before.</summary>
    public Task<string?> IconUriAsync(string name) =>
        _iconUris.TryGetValue(name, out var icon) && icon.IsValueCreated ? Task.FromResult(icon.Value) : Task.Run(() => IconUri(name));

    /// <summary>
    /// PNG data URI of the icon of one of the <see cref="Requirements"/>, loaded on the thread pool and kept; null when it has none (or without
    /// <see cref="LoadIcons"/>).
    /// </summary>
    public Task<string?> RequirementIconUriAsync(RequirementInfo requirement)
    {
        if (_loadRequirementIcon is not { } load) return Task.FromResult<string?>(null);
        var icon = _requirementIconUris.GetOrAdd(requirement, r => new Lazy<string?>(() => load(r)));
        return icon.IsValueCreated ? Task.FromResult(icon.Value) : Task.Run(() => icon.Value);
    }

    static List<RequirementInfo> ReadRequirements(IReadOnlyList<ContentSource> sources, Localisation? loc, ICollection<string> warnings, CancellationToken ct)
    {
        string Name(string folder, string key) => loc is null ? key : UnlockScanner.UnlockName(loc, folder, key);

        // The last definition of each key, with its source.
        Dictionary<string, (string Key, PdxBlock Block, string Source)> Definitions(string folder)
        {
            var definitions = new Dictionary<string, (string Key, PdxBlock Block, string Source)>(StringComparer.OrdinalIgnoreCase);
            foreach (var (source, rel) in MarketCatalog.Winners(sources, folder))
            {
                ct.ThrowIfCancellationRequested();
                if (MarketCatalog.TryRead(source, rel, warnings) is not { } text) continue;
                foreach (var e in ParadoxScriptParser.Parse(text).Entries)
                    if (e.Value is PdxBlock block && !e.Key.Equals("inline_script", StringComparison.OrdinalIgnoreCase)) definitions[e.Key] = (e.Key, block, source.Name);
            }
            return definitions;
        }

        var requirements = new List<RequirementInfo>();
        foreach (var d in Definitions("common/" + AscensionPerks.Folder).Values)
            requirements.Add(new RequirementInfo(RequirementKind.Perk, d.Key, Name(AscensionPerks.Folder, d.Key), d.Source, d.Block.GetString("icon"),
                AscensionPerks.IsHidden(d.Block)));

        // Adopting and finishing a tree are entries without an icon of their own.
        var treeOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tree in Definitions(TraditionTreeFolder).Values)
            foreach (var entry in new[] { tree.Block.GetString("adoption_bonus"), tree.Block.GetString("finish_bonus") }.OfType<string>())
                treeOf[entry] = TreeSprite + tree.Key;
        foreach (var d in Definitions(TraditionFolder).Values)
            requirements.Add(new RequirementInfo(RequirementKind.Tradition, d.Key, Name("traditions", d.Key), d.Source,
                d.Block.GetString("icon") ?? treeOf.GetValueOrDefault(d.Key)));

        foreach (var d in Definitions(CivicFolder).Values)
        {
            var kind = string.Equals(d.Block.GetString("is_origin"), "yes", StringComparison.OrdinalIgnoreCase) ? RequirementKind.Origin : RequirementKind.Civic;
            requirements.Add(new RequirementInfo(kind, d.Key, Name("civics", d.Key), d.Source, d.Block.GetString("icon")));
        }
        return requirements;
    }

    static List<TechInfo> ReadTechs(IReadOnlyList<ContentSource> sources, Func<string, string> name, ICollection<string> warnings, CancellationToken ct)
    {
        var definitions = new Dictionary<string, (TechDefinition Def, Dictionary<string, string> Locals)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (source, rel) in MarketCatalog.Winners(sources, TechDatabase.TechFolder).Where(f => IsDirectlyIn(f.Rel, TechDatabase.TechFolder)))
        {
            ct.ThrowIfCancellationRequested();
            if (MarketCatalog.TryRead(source, rel, warnings) is not { } text) continue;
            var locals = ScriptedVariables.Parse(text);
            foreach (var def in TechParser.Parse(text)) definitions[def.Key] = (def, locals);
        }

        // Global scripted variables are read only once a tier needs them.
        Dictionary<string, string>? globals = null;
        int? Tier(string? raw, Dictionary<string, string> locals)
        {
            if (raw is not null && raw.StartsWith('@')) raw = ScriptedVariables.Resolve(raw, locals, globals ??= MarketCatalog.ReadGlobals(sources, warnings, ct));
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tier) ? tier : null;
        }
        return definitions.Values
            .Select(d => new TechInfo(d.Def.Key, name(d.Def.Key), d.Def.Area, Tier(d.Def.Tier, d.Locals), d.Def.IsRepeatable, d.Def.Icon ?? d.Def.Key))
            .ToList();
    }

    // Icon names are file names, so a tech's icon is checked the same on every PC with the same mods.
    static List<string> ReadIcons(IReadOnlyList<ContentSource> sources)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var icons = new List<string>();
        foreach (var source in sources)
            foreach (var rel in source.Files(IconCache.IconFolder, ".dds"))
            {
                var name = Path.GetFileNameWithoutExtension(rel);
                if (IsDirectlyIn(rel, IconCache.IconFolder) && IconName.IsMatch(name) && seen.Add(name)) icons.Add(name);
            }
        icons.Sort(StringComparer.OrdinalIgnoreCase);
        return icons;
    }

    // A fanatic variant is the ethic's fanatic_variant when that ethic exists, else ethic_fanatic_<suffix> when that exists; an absolute
    // variant (Stellaris 4.6) likewise from absolute_variant, else ethic_absolute_<suffix>. Ethics named ethic_fanatic_… or
    // ethic_absolute_…, or with a regular_variant, are variants themselves.
    static List<EthicInfo> ReadEthics(Dictionary<string, PdxBlock> definitions, Func<string, string> name)
    {
        var keys = definitions.Keys.ToDictionary(k => k, StringComparer.OrdinalIgnoreCase);
        string? Existing(string? key) => key is not null && keys.TryGetValue(key, out var spelled) ? spelled : null;
        string? Variant(KeyValuePair<string, PdxBlock> d, string field, string prefix) =>
            Existing(d.Value.GetString(field))
            ?? (d.Key.StartsWith("ethic_", StringComparison.OrdinalIgnoreCase) ? Existing(prefix + d.Key["ethic_".Length..]) : null);
        return definitions
            .Where(d => !d.Key.StartsWith(FanaticPrefix, StringComparison.OrdinalIgnoreCase)
                && !d.Key.StartsWith(AbsolutePrefix, StringComparison.OrdinalIgnoreCase)
                && d.Value.GetString("regular_variant") is null)
            .Select(d => new EthicInfo(d.Key, name(d.Key), Variant(d, "fanatic_variant", FanaticPrefix), Variant(d, "absolute_variant", AbsolutePrefix)))
            .ToList();
    }

    static (List<ModifierInfo> Modifiers, bool FromLog) ReadModifiers(string? logPath, Localisation? loc, ICollection<string> warnings, CancellationToken ct)
    {
        string? Name(string key) => loc?.Get("mod_" + key) is { Length: > 0 } name ? name : null;

        if (logPath is not null && File.Exists(logPath))
        {
            try
            {
                if (ReadLog(logPath, Name, ct) is { Count: > 0 } logged) return (logged, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"{logPath}: {ex.Message}");
            }
        }

        // Every localised modifier name (mod_<key>, without the mod_<key>_desc descriptions): the modifiers known to have a name.
        var named = new Dictionary<string, ModifierInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var locKey in loc?.Keys ?? [])
            if (locKey.Length > 4 && locKey.StartsWith("mod_", StringComparison.OrdinalIgnoreCase) && !locKey.EndsWith("_desc", StringComparison.OrdinalIgnoreCase))
                named[locKey[4..]] = new ModifierInfo(locKey[4..], null, Name(locKey[4..]));
        return (named.Values.OrderBy(m => m.Key, StringComparer.OrdinalIgnoreCase).ToList(), false);
    }

    // The lines after the marker (all lines when there is none); a later line for a key wins. Categories share one string each.
    static List<ModifierInfo> ReadLog(string path, Func<string, string?> name, CancellationToken ct)
    {
        var lines = File.ReadAllLines(path);
        var start = Array.FindIndex(lines, l => l.Contains(LogMarker, StringComparison.Ordinal)) + 1;
        var categories = new Dictionary<string, string>(StringComparer.Ordinal);
        var modifiers = new Dictionary<string, ModifierInfo>(StringComparer.OrdinalIgnoreCase);
        for (var i = start; i < lines.Length; i++)
        {
            if (i % 4096 == 0) ct.ThrowIfCancellationRequested();
            var m = LogLine.Match(lines[i].TrimEnd());
            if (!m.Success) continue;
            var key = m.Groups[1].Value;
            var category = m.Groups[2].Value.Trim();
            if (!categories.TryGetValue(category, out var shared)) categories[category] = shared = category;
            modifiers[key] = new ModifierInfo(key, shared.Length == 0 ? null : shared, name(key));
        }
        return modifiers.Values.OrderBy(m => m.Key, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // "common/technology/x.txt" is directly in common/technology; "common/technology/category/x.txt" is not.
    static bool IsDirectlyIn(string rel, string folder) => rel.LastIndexOf('/') == folder.Length;
}
