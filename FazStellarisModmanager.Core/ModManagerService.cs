using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Game;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Paths;
using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Core;

public sealed record ResolvedPaths(string UserDir, string? GameDir, string? WorkshopDir);

/// <summary>
/// What Apply did: the dlc_load.json backup, whether the launcher playset was set, and a launcher problem to show (null if none).
/// <see cref="AddonsApplied"/>: Faz Addons was built and loaded after every mod. <see cref="AddonWarning"/>: why it wasn't although the
/// addon settings change the game, and the custom techs left out for errors (null if there was no problem).
/// <see cref="NativeWarning"/>: the mods with code that were left out of dlc_load.json and why, and a missing native loader (null if neither);
/// <see cref="NativeOff"/> is those mods.
/// </summary>
public sealed record ApplyResult(string? BackupPath, bool LauncherPlaysetSet, string? LauncherWarning, bool AddonsApplied = false, string? AddonWarning = null,
    string? NativeWarning = null, IReadOnlyList<NativeModStatus>? NativeOff = null)
{
    /// <summary>How many mods of the list were left out because their code may not run.</summary>
    public int NativeLeftOut => NativeOff?.Count ?? 0;

    /// <summary>The launcher, addon and native warnings together, or null when there are none.</summary>
    public string? Warning => string.Join(" ", new[] { LauncherWarning, AddonWarning, NativeWarning }.OfType<string>()) is { Length: > 0 } w ? w : null;
}

/// <summary>Stateful facade the UI talks to: settings, installed-mod library, saved lists, apply and launch. Mutating calls are serialized; property reads return the last published state.</summary>
public sealed class ModManagerService
{
    readonly Lock _gate = new();
    readonly AppPaths _paths;
    readonly Func<string?, string?> _findGameDir;
    HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="findGameDir">Maps the configured game dir (or null) to a valid install; defaults to <see cref="GameLocator.FindGameDir"/>.</param>
    public ModManagerService(AppPaths paths, Func<string?, string?>? findGameDir = null)
    {
        _paths = paths;
        _findGameDir = findGameDir ?? (dir => GameLocator.FindGameDir(dir));
        Settings = SettingsStore.Load(paths.Settings);
        Lists = new ModListStore(paths.Lists);
    }

    public AppPaths Paths => _paths;
    public AppSettings Settings { get; private set; }
    public ModListStore Lists { get; }
    public IReadOnlyList<InstalledMod> Library { get; private set; } = [];

    /// <summary>Problems (unreadable descriptors, etc.) from the last <see cref="RefreshLibrary"/>.</summary>
    public IReadOnlyList<string> LibraryErrors { get; private set; } = [];

    /// <summary>The user folder the game and the native loader use; native mods only work when the manager uses the same one.</summary>
    public Func<string> DefaultUserDir { get; set; } = GameLocator.DefaultUserDir;

    /// <summary>False when Settings point the manager at another user folder than the game's own.</summary>
    public bool UserDirIsDefault
    {
        get
        {
            try
            {
                return string.Equals(Trimmed(Resolve().UserDir), Trimmed(DefaultUserDir()), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException) { return false; }

            static string Trimmed(string dir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        }
    }

    /// <summary>Whether each mod of the list carries code and may run it, read fresh from disk (see <see cref="NativeCheck.Check"/>).</summary>
    public List<NativeModStatus> CheckNative(ModList list) => NativeCheck.Check(list, Resolve().UserDir, UserDirIsDefault);

    /// <summary>The mods of the list whose code waits for approval, to ask about before an Apply.</summary>
    public List<NativeModStatus> NativeToApprove(ModList list) => CheckNative(list).Where(s => s.Status == NativeStatus.NeedsApproval).ToList();

    /// <summary>
    /// Records the user's agreement to run the code of these mods, exactly as it was when <see cref="CheckNative"/> hashed it. Entries
    /// that are not waiting for approval (not native, Workshop, broken) are ignored.
    /// </summary>
    public void ApproveNative(IEnumerable<NativeModStatus> accepted)
    {
        var add = accepted
            .Where(s => s is { Status: NativeStatus.NeedsApproval, Info: { Manifest: not null, Sha256: not null } })
            .Select(s => new NativeApproval(s.Entry.DescriptorRel, s.Info!.Manifest!.CodeFile, s.Info.Sha256!))
            .ToList();
        lock (_gate) NativeApprovals.Approve(Resolve().UserDir, add);
    }

    /// <summary>True when the Stellaris Native Loader (version.dll and snl.dll) is in the game folder.</summary>
    public static bool NativeLoaderInstalled(string gameDir) =>
        File.Exists(Path.Combine(gameDir, "version.dll")) && File.Exists(Path.Combine(gameDir, "snl.dll"));

    public ResolvedPaths Resolve()
    {
        var user = string.IsNullOrWhiteSpace(Settings.UserDir) ? GameLocator.DefaultUserDir() : Settings.UserDir;
        var game = _findGameDir(Settings.GameDir);
        return new ResolvedPaths(user, game, game is null ? null : GameLocator.WorkshopDirFor(game));
    }

    /// <summary>The user folder's "save games" folder, or null when the paths can't be resolved.</summary>
    public string? SaveGamesDir()
    {
        try { return Path.Combine(Resolve().UserDir, "save games"); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    public void UpdateSettings(AppSettings settings)
    {
        lock (_gate)
        {
            SettingsStore.Save(_paths.Settings, settings);
            Settings = settings;
        }
    }

    /// <summary>Creates missing mod/ugc_&lt;id&gt;.mod descriptors for downloaded Workshop items, then rescans mod/*.mod.</summary>
    public IReadOnlyList<InstalledMod> RefreshLibrary()
    {
        lock (_gate)
        {
            var p = Resolve();
            var errors = new List<string>();
            if (p.WorkshopDir is not null) ModLibrary.EnsureWorkshopDescriptors(p.UserDir, p.WorkshopDir, errors);
            var lib = ModLibrary.Scan(p.UserDir, errors);
            lib.RemoveAll(m => AddonMod.IsAddon(m.DescriptorRel)); // generated by Apply, never a mod of the manager
            var installed = new HashSet<string>(lib.Select(m => m.DescriptorRel), StringComparer.OrdinalIgnoreCase);
            Library = lib;
            LibraryErrors = errors;
            _installed = installed;
            return lib;
        }
    }

    /// <summary><see cref="RefreshLibrary"/> on a background thread. UI code should prefer it so the window doesn't freeze on large mod folders.</summary>
    public Task<IReadOnlyList<InstalledMod>> RefreshLibraryAsync() => Task.Run(RefreshLibrary);

    public bool IsInstalled(ModListEntry entry) => _installed.Contains(entry.DescriptorRel);

    /// <summary>The mods currently enabled in dlc_load.json, as a list. Uses names from the last <see cref="RefreshLibrary"/>, so call that first.</summary>
    /// <exception cref="InvalidDataException">dlc_load.json is corrupt (this is not an <see cref="IOException"/>).</exception>
    public ModList ImportCurrent(string name) => ModList.FromDlcLoad(name, DlcLoadFile.Read(Resolve().UserDir), Library);

    /// <summary>Checked by <see cref="Apply"/>: while the Paradox launcher runs it would overwrite dlc_load.json from its own playset.</summary>
    public Func<bool> IsLauncherRunning { get; set; } = LauncherPlaysetFile.IsLauncherRunning;

    /// <summary>
    /// The addon settings Apply builds Faz Addons from (null: addons off). The app makes it a session player's host's settings, else this
    /// PC's own (see <see cref="AddonService.EffectiveFor"/>).
    /// </summary>
    public Func<AddonSettings?> EffectiveAddons { get; set; } = () => null;

    /// <summary>
    /// Writes the list to dlc_load.json (after backing up the old file), then makes it the Paradox launcher's active playset,
    /// so opening the launcher keeps it. Refuses while the launcher runs. Launcher database problems are returned as a warning.
    /// When the <see cref="EffectiveAddons"/> change the game, Faz Addons is built for the list's mods first and loaded after every mod;
    /// if it can't be built or written, the list is applied without it and <see cref="ApplyResult.AddonWarning"/> says why.
    /// </summary>
    public ApplyResult Apply(ModList list)
    {
        if (IsLauncherRunning()) throw new InvalidOperationException("Close the Paradox launcher first, or it will overwrite your mod list.");
        lock (_gate)
        {
            var paths = Resolve();
            var user = paths.UserDir;
            // Faz Addons is never a mod of the list: it is appended below when built.
            var mods = list with { Mods = list.Mods.Where(m => !AddonMod.IsAddon(m.DescriptorRel)).ToList() };
            // A mod whose code may not run is left out whole: its script must not load without its code.
            var native = NativeCheck.Check(mods, user, UserDirIsDefault);
            var off = native.Where(s => s.Status is not (NativeStatus.NotNative or NativeStatus.Ok)).ToList();
            if (off.Count > 0) mods = mods with { Mods = mods.Mods.Where(m => !off.Any(s => ReferenceEquals(s.Entry, m))).ToList() };
            var nativeWarning = NativeWarningFor(off, native.Count(s => s.Status == NativeStatus.Ok), paths.GameDir);
            var (addonsApplied, addonWarning) = WriteAddons(paths, mods, EffectiveAddons());
            var load = mods.ToDlcLoad();
            if (addonsApplied) load.EnabledMods.Add(AddonMod.DescriptorRel);
            var backup = DlcLoadFile.Write(user, load, _paths.Backups);
            var sync = LauncherPlaysetFile.Write(user, load.EnabledMods, _paths.Backups, DateTimeOffset.UtcNow);
            var warnings = new List<string>();
            if (sync.Warning is { } w) warnings.Add(w);
            if (sync.Skipped.Count > 0) warnings.Add("Not added to the launcher playset (descriptor missing): " + string.Join(", ", sync.Skipped) + ".");
            return new ApplyResult(backup, sync.Written, warnings.Count == 0 ? null : string.Join(" ", warnings), addonsApplied, addonWarning, nativeWarning, off);
        }
    }

    // "Left out of the game: A (code not approved), B (...)." plus how to approve and the missing-loader note, or null.
    static string? NativeWarningFor(List<NativeModStatus> off, int enabled, string? gameDir)
    {
        var parts = new List<string>();
        if (off.Count > 0)
        {
            parts.Add("Left out of the game: " + string.Join(", ", off.Select(s => $"{s.Entry.Name} ({s.Reason})")) + ".");
            if (off.Any(s => s.Status == NativeStatus.NeedsApproval)) parts.Add("Approve it with Apply on the Mods tab, or with Match host in a session.");
        }
        if (enabled > 0 && gameDir is not null && !NativeLoaderInstalled(gameDir))
            parts.Add($"The native loader is not installed in the game folder, so the code of {enabled} native {(enabled == 1 ? "mod" : "mods")} will not run.");
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    // Builds Faz Addons from the game and the list's mods and writes it, when the settings can change the game. Returns whether it should
    // load; a missing game folder or an IO problem is a warning instead (the folder may be left part-written, but it isn't loaded), as are
    // custom techs and vassal terms left out for errors. The catalogs are read from the mod files alone (no names, icons or modifiers.log),
    // as errors need.
    static (bool Applied, string? Warning) WriteAddons(ResolvedPaths paths, ModList list, AddonSettings? settings)
    {
        if (settings is not { MayChangeGame: true }) return (false, null);
        const string NotLoaded = "Faz Addons was not loaded: ";
        if (paths.GameDir is not { } gameDir) return (false, NotLoaded + "Stellaris install not found. Set the game folder in Settings.");
        List<ContentSource>? sources = null;
        string? notAdded = null;
        try
        {
            sources = TechSources.Build(gameDir, paths.UserDir, list, new List<string>());
            var market = settings.Marketplace is { Enabled: true, ChangeCount: > 0 } ? MarketCatalog.Build(sources) : MarketCatalog.Empty;
            var vassalOn = settings.VassalTerms is { Enabled: true, IsEmpty: false };
            // The vassal terms need the ethics and modifiers of the tech catalog for their levels and bonuses.
            var techs = vassalOn || settings.Technologies is { Enabled: true, Techs.Count: > 0 } ? TechAddonCatalog.Build(sources) : TechAddonCatalog.Empty;
            var vassal = vassalOn ? VassalCatalog.Build(sources) : VassalCatalog.Empty;
            notAdded = NotAdded(settings, techs, vassal);
            var output = AddonBuilder.Build(new AddonCatalogs(market, techs, vassal), settings, GameVersion.Read(gameDir));
            if (!output.HasChanges) return (false, notAdded);
            AddonMod.Write(paths.UserDir, output);
            return (true, notAdded);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return (false, string.Join(" ", new[] { notAdded, NotLoaded + ex.Message }.OfType<string>()));
        }
        finally
        {
            foreach (var s in sources ?? []) s.Dispose();
        }
    }

    // "Not added (fix on the Addons tab): Name (first error); …." for the custom techs and vassal terms items the build leaves out (of the
    // addons that are on), or null.
    static string? NotAdded(AddonSettings settings, TechAddonCatalog techs, VassalCatalog vassal)
    {
        var skipped = new List<string>();
        if (settings.Technologies is { Enabled: true, Techs: { Count: > 0 } all }) skipped.AddRange(NotAddedTechs(all, techs));
        if (settings.VassalTerms is { Enabled: true } terms) skipped.AddRange(NotAddedVassalTerms(terms, vassal, techs));
        return skipped.Count == 0 ? null : "Not added (fix on the Addons tab): " + string.Join("; ", skipped) + ".";
    }

    // "Name (first error)" for each custom tech the build leaves out.
    static IEnumerable<string> NotAddedTechs(IReadOnlyList<CustomTech> all, TechAddonCatalog catalog)
    {
        var buildable = TechValidator.Buildable(all, catalog);
        return all
            .Where(t => !buildable.Any(b => ReferenceEquals(b, t)))
            .Select(t =>
            {
                var error = TechValidator.Validate(t, all, catalog).FirstOrDefault(i => i.Level == TechIssueLevel.Error)?.Message;
                return Skipped(Label(t.Name, t.Key, "Unnamed technology"), error);
            })
            .ToList();
    }

    // "Name (first error)" for each custom type and group, and "changes to key (first error)" for each change to a built-in one, that the
    // build leaves out.
    static IEnumerable<string> NotAddedVassalTerms(VassalTermsSettings settings, VassalCatalog catalog, TechAddonCatalog techs)
    {
        var check = VassalValidator.Check(settings, catalog, techs);
        static IEnumerable<string> Of<T>(IReadOnlyList<T>? items, IReadOnlyList<IReadOnlyList<VassalIssue>> issues, Func<T, string> label) =>
            (items ?? []).Select((item, i) => (item, error: issues[i].FirstOrDefault(x => x.Level == TechIssueLevel.Error)))
                .Where(x => x.error is not null)
                .Select(x => Skipped(label(x.item), x.error!.Message));
        return Of(settings.Types, check.Types, t => Label(t.Name, t.Key, "Unnamed subject type"))
            .Concat(Of(settings.BaseTypeEdits, check.TypeEdits, e => "changes to " + e.Type))
            .Concat(Of(settings.Groups, check.Groups, g => Label(g.Name, g.Key, "Unnamed resource group")))
            .Concat(Of(settings.BaseGroupEdits, check.GroupEdits, e => "changes to " + e.Group))
            .ToList();
    }

    static string Label(string? name, string? key, string unnamed) =>
        !string.IsNullOrWhiteSpace(name) ? name.Trim() : !string.IsNullOrEmpty(key) ? key : unnamed;

    static string Skipped(string label, string? error) => $"{label} ({(error ?? "it has errors").TrimEnd('.')})";

    /// <summary>Dupe groups (clashing descriptor names) with at least one member in the list. Uses the last <see cref="RefreshLibrary"/>.</summary>
    public IReadOnlyList<DupeGroup> DupesIn(ModList list)
    {
        var rels = RelsOf(list);
        return DupeConflicts.Find(Library).Where(g => g.Mods.Any(m => rels.Contains(m.DescriptorRel))).ToList();
    }

    /// <summary>
    /// Renames the unkept members of each group (descriptor + launcher database), then rescans. Refuses while the launcher runs.
    /// Launcher database problems are returned as <see cref="DupeResolution.LauncherWarning"/>.
    /// </summary>
    public DupeResolution ResolveDupes(IReadOnlyList<DupeChoice> choices)
    {
        if (IsLauncherRunning()) throw new InvalidOperationException("Close the Paradox launcher first, or it will overwrite your mod list.");
        try
        {
            lock (_gate) return DupeResolver.Resolve(Resolve().UserDir, choices, _paths.Backups, DateTimeOffset.UtcNow);
        }
        finally
        {
            RefreshLibrary(); // also after a failure part-way, so the shown names match the files
        }
    }

    /// <summary><see cref="ResolveDupes"/> for every group touching the list, keeping each group's default copy.</summary>
    public DupeResolution ResolveDupesWithDefaults(ModList list)
    {
        var rels = RelsOf(list);
        var choices = DupesIn(list).Select(g => new DupeChoice(g, DupeConflicts.DefaultKeep(g, rels))).ToList();
        return choices.Count == 0 ? new DupeResolution([], null, null) : ResolveDupes(choices);
    }

    static HashSet<string> RelsOf(ModList list) =>
        new(list.Mods.Select(m => m.DescriptorRel.Replace((char)92, '/')), StringComparer.OrdinalIgnoreCase);

    /// <summary>When set and returning a reason, <see cref="Launch"/> refuses with that reason (e.g. while Workshop downloads run).</summary>
    public Func<string?>? LaunchBlockedReason { get; set; }

    public void Launch()
    {
        if (LaunchBlockedReason?.Invoke() is { } reason) throw new InvalidOperationException(reason);
        lock (_gate)
        {
            var game = Resolve().GameDir
                ?? throw new InvalidOperationException("Stellaris install not found. Set the game folder in Settings.");
            GameLauncher.Launch(game);
        }
    }
}
