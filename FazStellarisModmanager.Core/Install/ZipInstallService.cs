using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Lists;

namespace FazStellarisModmanager.Core.Install;

/// <summary>A mod of a dropped zip and what installing it would do; <see cref="Reason"/> says why a <see cref="InstallState.Kept"/> one can't be.</summary>
public sealed record ZipChoice(ZipContents Zip, ZipMod Mod, InstallState State, string? Reason);

/// <summary>
/// Installs mods from zips dropped on the window. New mods go in at once; when a copy is already installed, <see cref="Asking"/> holds what
/// was found until <see cref="InstallAsync"/> or <see cref="Dismiss"/>. It never changes the mod list by itself and never approves code.
/// Call it from the UI thread; the work runs in the background and <see cref="Changed"/> comes back on the caller's context.
/// </summary>
/// <param name="recycle">moves a folder to the Recycle Bin</param>
public sealed class ZipInstallService(ModManagerService manager, Action<string> recycle)
{
    const int MaxNames = 6;

    // What the drop being asked about had to say besides its mods; shown with the result.
    List<string> _problems = [], _notes = [];

    /// <summary>The mods to choose from, or null when nothing is being asked.</summary>
    public IReadOnlyList<ZipChoice>? Asking { get; private set; }
    public bool IsBusy { get; private set; }

    /// <summary>The result of the last drop, or null.</summary>
    public string? Message { get; private set; }
    public bool IsError { get; private set; }

    /// <summary>The library's entries for the mods the last install wrote.</summary>
    public IReadOnlyList<InstalledMod> Installed { get; private set; } = [];

    /// <summary>Goes up when mods were installed and the library was read again.</summary>
    public int Version { get; private set; }

    /// <summary>Goes up when <see cref="AddTo"/> changed the list.</summary>
    public int ListVersion { get; private set; }

    /// <summary>Runs after an install, before <see cref="Changed"/>: to drop what is cached about mod files.</summary>
    public Action? AfterInstall { get; init; }

    public event Action? Changed;

    /// <summary>Installs the new mods of these files, or asks first when one of them is installed already. Never throws.</summary>
    public async Task DropAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (IsBusy || Asking is not null)
        {
            Say("Finish the current install first.", true);
            return;
        }
        var zips = paths.Where(p => p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(p)).ToList();
        (_problems, _notes, Installed) = ([], [], []);
        if (zips.Count < paths.Count) _problems.Add("Only .zip files can be installed.");
        if (zips.Count == 0)
        {
            Say(_problems[0], true);
            return;
        }

        (IsBusy, Message, IsError) = (true, null, false);
        Changed?.Invoke();
        List<ZipChoice> found;
        try { found = await Task.Run(() => Look(zips)); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            IsBusy = false;
            Say(e.Message, true);
            return;
        }
        if (found.Any(c => c.State == InstallState.Replaces))
        {
            (IsBusy, Asking) = (false, found);
            Changed?.Invoke();
            return;
        }
        _problems.AddRange(found.Where(c => c.State == InstallState.Kept).Select(c => Sentence($"{c.Mod.Name}: {c.Reason}")));
        await RunAsync(found.Where(c => c.State == InstallState.New).ToList());
    }

    /// <summary>Installs the chosen ones of <see cref="Asking"/>. Never throws.</summary>
    public Task InstallAsync(IReadOnlyCollection<ZipChoice> chosen)
    {
        if (IsBusy || Asking is null) return Task.CompletedTask;
        Asking = null;
        return RunAsync(chosen.Where(c => c.State != InstallState.Kept).ToList());
    }

    /// <summary>Closes the question without installing anything, or clears the result.</summary>
    public void Dismiss()
    {
        if (IsBusy) return;
        (Asking, Message, IsError) = (null, null, false);
        Changed?.Invoke();
    }

    /// <summary>Whether <see cref="AddTo"/> would add something.</summary>
    public bool CanAddTo(EditedModList list) =>
        list.Loaded && Installed.Any(m => !list.Mods.Any(e => string.Equals(e.Key, m.Key, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Adds the mods just installed to the list being edited.</summary>
    public void AddTo(EditedModList list)
    {
        if (!CanAddTo(list)) return;
        var added = Installed.Where(m => !list.Mods.Any(e => string.Equals(e.Key, m.Key, StringComparison.OrdinalIgnoreCase))).ToList();
        ModListEditor.AddRange(list.Mods, added);
        list.Touch();
        ListVersion++;
        Say($"Added {Names(added.Select(m => m.Name).ToList())} to your list. Click Apply on the Mods tab to use {(added.Count == 1 ? "it" : "them")}.", false);
    }

    // Reads the zips and compares their mods with what is installed.
    List<ZipChoice> Look(List<string> zips)
    {
        var userDir = manager.Resolve().UserDir;
        var found = new List<ZipChoice>();
        var others = 0;
        foreach (var path in zips)
        {
            var zipName = Path.GetFileName(path);
            try
            {
                var zip = ModZip.Read(path);
                foreach (var mod in zip.Mods)
                {
                    var twin = found.FirstOrDefault(c => Same(c.Mod.File, mod.File) || Same(c.Mod.Folder, mod.Folder));
                    if (twin is not null)
                    {
                        _notes.Add($"{mod.Name} from {zipName}: it is in {Path.GetFileName(twin.Zip.ZipPath)} too.");
                        continue;
                    }
                    var (state, reason) = ZipInstaller.StateOf(mod, userDir);
                    found.Add(new ZipChoice(zip, mod, state, reason));
                }
                _notes.AddRange(zip.Skipped.Select(s => $"Not installed: {s}."));
                others += zip.OtherFiles;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _problems.Add(Sentence($"{zipName}: {e.Message}"));
            }
        }
        if (others > 0) _notes.Add($"{others} other {(others == 1 ? "file" : "files")} in the {(zips.Count == 1 ? "zip" : "zips")} {(others == 1 ? "was" : "were")} not installed.");
        return found;
    }

    async Task RunAsync(List<ZipChoice> choices)
    {
        (IsBusy, Message, IsError) = (true, null, false);
        Changed?.Invoke();
        var done = new List<ZipChoice>();
        try
        {
            var userDir = manager.Resolve().UserDir;
            await Task.Run(() =>
            {
                foreach (var c in choices) InstallOne(c, userDir, done);
            });
            if (done.Count > 0)
            {
                var library = await manager.RefreshLibraryAsync();
                Installed = done.Select(c => library.FirstOrDefault(m => Same(m.DescriptorRel, $"mod/{c.Mod.File}.mod"))).OfType<InstalledMod>().ToList();
                AfterInstall?.Invoke();
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { _problems.Add(Sentence(e.Message)); }
        if (done.Count > 0) Version++;
        IsBusy = false;
        Say(Result(done), done.Count == 0 || _problems.Count > 0);
    }

    void InstallOne(ZipChoice c, string userDir, List<ZipChoice> done)
    {
        try
        {
            if (ZipInstaller.Install(c.Zip.ZipPath, c.Mod, userDir, recycle) is { } note) _problems.Add(note);
            done.Add(c);
        }
        catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
        {
            _problems.Add(Sentence($"{c.Mod.Name}: {e.Message}"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _problems.Add(Sentence($"{c.Mod.Name} could not be written to {Path.Combine(userDir, "mod")}: {e.Message}")
                + (c.State == InstallState.Replaces ? " If Stellaris is running, close it and try again." : ""));
        }
    }

    string Result(List<ZipChoice> done)
    {
        List<string> Of(InstallState state) => done.Where(c => c.State == state).Select(c => c.Mod.Name).ToList();
        var parts = new List<string>();
        if (Of(InstallState.New) is { Count: > 0 } fresh) parts.Add($"Installed {Names(fresh)}.");
        if (Of(InstallState.Replaces) is { Count: > 0 } replaced) parts.Add($"Replaced {Names(replaced)}.");
        if (done.Count == 0) parts.Add("Nothing was installed.");
        return string.Join(" ", parts.Concat(_problems).Concat(_notes));
    }

    void Say(string message, bool error)
    {
        (Message, IsError) = (message, error);
        Changed?.Invoke();
    }

    static string Names(List<string> names) =>
        names.Count > MaxNames ? $"{string.Join(", ", names.Take(MaxNames))} and {names.Count - MaxNames} more"
        : names.Count > 1 ? $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}"
        : names[0];

    static string Sentence(string text) => text.TrimEnd('.', ' ') + ".";

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
