using System.Collections.Concurrent;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Game;
using FazStellarisModmanager.Core.Lists;

namespace FazStellarisModmanager.Core.Technology;

/// <summary>Pictures of the game's ascension perk card and tooltip.</summary>
public enum PerkArt { Background, Frame, Line, Yes, No, Physics, Society, Engineering }

/// <summary>Which mod list to build from: ListName null = the mods enabled in dlc_load.json.</summary>
public sealed record TechTreeChoice(string Label, string? ListName);

/// <summary>A built tree plus the sources it came from (kept open so icons can be read).</summary>
public sealed record TechTree(string Label, TechDatabase Database, IReadOnlyList<ContentSource> Sources)
{
    /// <summary>Icon key to PNG data URI (null = no/undecodable icon), filled by the background prewarm.</summary>
    internal ConcurrentDictionary<string, string?> Icons { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Event sprite name to its picture's PNG data URI, decoded once (lazily, one decode per sprite); failed decodes are removed so they can retry.</summary>
    internal ConcurrentDictionary<string, Lazy<Task<string?>>> Pictures { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>UI facade: builds trees off the UI thread (one at a time) and serves icons. <see cref="Changed"/> may fire on any thread.</summary>
public sealed class TechTreeService
{
    public const string CurrentGameLabel = "Current game (dlc_load.json)";

    readonly ModManagerService _manager;
    readonly IconCache _icons;
    readonly SemaphoreSlim _build = new(1, 1);
    volatile TechTree? _current;
    volatile string? _progress;
    long _lastProgress;
    Task _prewarm = Task.CompletedTask;
    CancellationTokenSource? _prewarmCts;

    public TechTreeService(ModManagerService manager)
    {
        _manager = manager;
        _icons = new IconCache(manager.Paths.Icons);
        Research = new ResearchStateStore(manager.Paths.Research);
        _ = Task.Run(() =>
        {
            try { _icons.Prune(TimeSpan.FromDays(60)); }
            catch (Exception) { /* best effort */ }
        });
    }

    public TechTree? Current => _current;
    public bool IsBuilding => _build.CurrentCount == 0;
    public string? Progress => _progress;
    /// <summary>The current icon prewarm (or a completed task); await it in tests.</summary>
    public Task IconsReady => _prewarm;
    public event Action? Changed;

    /// <summary>Researched marks and route targets, saved per mod-list choice label.</summary>
    public ResearchStateStore Research { get; }

    /// <summary>How many icons of the current tree are ready; changes while the background prewarm runs.</summary>
    public int IconCount => _current?.Icons.Count ?? 0;

    public IReadOnlyList<TechTreeChoice> Choices() =>
        [new TechTreeChoice(CurrentGameLabel, null), .. _manager.Lists.LoadAll().Select(l => new TechTreeChoice(l.Name, l.Name))];

    /// <summary>Builds the tree for a choice. On failure the previous tree stays current.</summary>
    public async Task BuildAsync(TechTreeChoice choice, CancellationToken ct = default)
    {
        await _build.WaitAsync(ct);
        try
        {
            Report("Reading mod list…", force: true);
            var tree = await Task.Run(() => BuildCore(choice, ct), ct);
            var old = _current;
            var oldTask = _prewarm;
            var oldCts = _prewarmCts;
            _current = tree;
            var cts = new CancellationTokenSource();
            _prewarmCts = cts;
            _prewarm = Task.Run(() => PrewarmAsync(tree, cts.Token));
            if (oldCts is not null)
            {
                try { await oldCts.CancelAsync(); }
                catch (Exception) { }
            }
            try { await oldTask; }
            catch (Exception) { /* cancelled or failed: either way it is finished */ }
            oldCts?.Dispose();
            if (old is not null)
                foreach (var s in old.Sources) s.Dispose();
        }
        finally
        {
            _build.Release();
            Report(null, force: true);
        }
    }

    async Task<TechTree> BuildCore(TechTreeChoice choice, CancellationToken ct)
    {
        await _manager.RefreshLibraryAsync();
        var paths = _manager.Resolve();
        var gameDir = paths.GameDir ?? throw new InvalidOperationException("Stellaris install not found. Set the game folder in Settings.");
        // The current game includes Faz Addons (its custom techs) when dlc_load.json loads it; saved lists never do.
        ModList list;
        var includeAddon = false;
        if (choice.ListName is null)
        {
            var load = DlcLoadFile.Read(paths.UserDir);
            list = ModList.FromDlcLoad("Current game", load, _manager.Library);
            includeAddon = load.EnabledMods.Any(AddonMod.IsAddon);
        }
        else
        {
            list = _manager.Lists.Load(choice.ListName) ?? throw new InvalidOperationException($"Saved list '{choice.ListName}' not found.");
        }
        var warnings = new List<string>();
        var sources = TechSources.Build(gameDir, paths.UserDir, list, warnings, includeAddon);
        try
        {
            var db = TechDatabase.Build(sources, warnings, new ProgressSink(this), ct);
            return new TechTree(choice.Label, db, sources);
        }
        catch
        {
            foreach (var s in sources) s.Dispose();
            throw;
        }
    }

    /// <summary>Largest side, in pixels, of event pictures (the game's are 450 x 150).</summary>
    public const int EventPictureSize = 512;

    /// <summary>
    /// PNG data URI of an event's picture, decoded once per tree on the thread pool; null when the sprite or texture is missing.
    /// A null or failed result is not kept, so a later call retries.
    /// </summary>
    public Task<string?> EventPictureAsync(GameEvent ev) => EventPictureAsync(ev.Picture);

    /// <summary>PNG data URI of an event picture by sprite name (see <see cref="EventPictureAsync(GameEvent)"/>).</summary>
    public async Task<string?> EventPictureAsync(string? picture)
    {
        if (_current is not { } tree || picture is not { } sprite) return null;
        var entry = tree.Pictures.GetOrAdd(sprite, name => new Lazy<Task<string?>>(() => Task.Run(() =>
        {
            if (tree.Database.Sprites.Find(name) is not { } info) return null;
            var icon = new IconRef(info.TextureFile, Math.Clamp(info.DefaultFrame ?? 1, 1, info.Frames), info.Frames);
            return _icons.DataUri(tree.Sources, icon, EventPictureSize);
        })));
        string? uri = null;
        try { uri = await entry.Value; }
        finally
        {
            if (uri is null) tree.Pictures.TryRemove(new KeyValuePair<string, Lazy<Task<string?>>>(sprite, entry));
        }
        return uri;
    }

    /// <summary>PNG data URI for a tech's icon in the current tree, or null (memo lookup, no IO).</summary>
    public string? IconUri(Tech tech) => _current?.Icons.TryGetValue(tech.IconKey, out var u) == true ? u : null;

    /// <summary>PNG data URI for an unlock's icon in the current tree, or null (memo lookup, no IO).</summary>
    public string? UnlockIconUri(Unlock unlock) => _current?.Icons.TryGetValue(UnlockKey(unlock), out var u) == true ? u : null;

    /// <summary>PNG data URI for a stat bonus icon in the current tree, or null (memo lookup, no IO).</summary>
    public string? BonusIconUri(StatBonus bonus) => _current?.Icons.TryGetValue(BonusKey(bonus), out var u) == true ? u : null;

    /// <summary>PNG data URI for one empire-dependent variant of a stat bonus (index into <see cref="StatBonus.Variants"/>), or null.</summary>
    public string? BonusIconUri(StatBonus bonus, int variant) => _current?.Icons.TryGetValue(VariantKey(bonus, variant), out var u) == true ? u : null;

    /// <summary>PNG data URI of an ascension perk's icon, for perks that give technologies and those they need, or null (memo lookup, no IO).</summary>
    public string? PerkIconUri(string key) => _current?.Icons.TryGetValue(PerkKey(key), out var u) == true ? u : null;

    /// <summary>PNG data URI of a picture of the game's perk card, or null when the game has no such file (memo lookup, no IO).</summary>
    public string? PerkArtUri(PerkArt art) => _current?.Icons.TryGetValue(ArtKey(art), out var u) == true ? u : null;

    static readonly (PerkArt Art, string Path)[] PerkArtFiles =
    [
        (PerkArt.Background, "gfx/interface/planetview/planet_view_middle.dds"),
        (PerkArt.Frame, "gfx/interface/flags/empire_flag_64_frame.dds"),
        (PerkArt.Line, "gfx/interface/planetview/line_medium.dds"),
        (PerkArt.Yes, "gfx/interface/icons/text_icons/trigger_yes.dds"),
        (PerkArt.No, "gfx/interface/icons/text_icons/trigger_no.dds"),
        (PerkArt.Physics, "gfx/interface/icons/resources/physics_research.dds"),
        (PerkArt.Society, "gfx/interface/icons/resources/society_research.dds"),
        (PerkArt.Engineering, "gfx/interface/icons/resources/engineering_research.dds"),
    ];

    // The card's background is 562 pixels wide; the pictures are kept at their own size.
    const int PerkArtSize = 600;

    static string ArtKey(PerkArt art) => $"art:{art}";

    static string PerkKey(string key) => $"u:{AscensionPerks.Folder}/{key}";

    static string UnlockKey(Unlock u) => $"u:{u.KindFolder}/{u.Id}";

    static string BonusKey(StatBonus b) => b.IsNegative ? $"m:{b.Key}:neg" : $"m:{b.Key}";

    static string VariantKey(StatBonus b, int variant) => $"{BonusKey(b)}:v{variant}";

    async Task PrewarmAsync(TechTree tree, CancellationToken ct)
    {
        try
        {
            var db = tree.Database;
            // One listing of every .dds under gfx per source, instead of a stat call per source per icon.
            var gfxFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in tree.Sources)
            {
                try
                {
                    foreach (var f in s.Files("gfx", ".dds")) gfxFiles.Add(f.Replace((char)92, '/'));
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { }
            }
            bool Exists(string path) => gfxFiles.Contains(path.Replace((char)92, '/'));

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var work = new List<(string Key, Func<IconRef?> Resolve, int Size)>();
            void Add(string key, Func<IconRef?> resolve, int size = IconCache.MaxIconSize)
            {
                if (seen.Add(key)) work.Add((key, resolve, size));
            }
            foreach (var (art, path) in PerkArtFiles) Add(ArtKey(art), () => new IconRef(path), PerkArtSize);
            foreach (var perk in db.Perks.SelectMany(p => p.NeedsPerks.Append(p.Key)))
                Add(PerkKey(perk), () => IconResolver.ForUnlock(null, null, AscensionPerks.Folder, perk, db.Sprites, Exists));
            foreach (var t in db.Techs.Values)
                if (!string.IsNullOrEmpty(t.IconKey)) Add(t.IconKey, () => IconResolver.ForTech(t.IconKey));
            foreach (var u in db.AllUnlocks)
                Add(UnlockKey(u), () => IconResolver.ForUnlock(u.Icon, u.IconFrame, u.KindFolder, u.Id, db.Sprites, Exists));
            foreach (var b in db.Techs.Values.SelectMany(t => t.Details.Bonuses).Concat(db.Perks.SelectMany(p => p.Bonuses)))
            {
                Add(BonusKey(b), () => IconResolver.ForBonus(b, Exists, db.Sprites));
                for (var i = 0; i < b.Variants.Count; i++)
                {
                    var variant = b with { IconTag = b.Variants[i].IconTag };
                    Add(VariantKey(b, i), () => IconResolver.ForBonus(variant, Exists, db.Sprites));
                }
            }

            var done = 0;
            await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, (item, token) =>
            {
                var icon = item.Resolve();
                var uri = icon is null ? null : _icons.DataUri(tree.Sources, icon, item.Size);
                if (uri is not null) tree.Icons[item.Key] = uri;
                Report($"Loading icons… {Interlocked.Increment(ref done)}/{work.Count}", force: false);
                return ValueTask.CompletedTask;
            });
        }
        catch (OperationCanceledException) { return; }
        finally
        {
            if (!ct.IsCancellationRequested) Report(null, force: true);
        }
    }

    sealed class ProgressSink(TechTreeService owner) : IProgress<string>
    {
        public void Report(string value) => owner.Report(value, force: false);
    }

    void Report(string? text, bool force)
    {
        _progress = text;
        var now = Environment.TickCount64;
        if (!force && now - Interlocked.Read(ref _lastProgress) < 150) return;
        Interlocked.Exchange(ref _lastProgress, now);
        if (Changed is not { } handlers) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action>())
        {
            try { handler(); }
            catch (Exception) { /* a faulty subscriber must not break building */ }
        }
    }
}
