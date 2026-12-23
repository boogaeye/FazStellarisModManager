using System.IO.Compression;
using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.IO;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Snapshots;

namespace FazStellarisModmanager.Core.Install;

/// <summary>What installing a mod would do: add it, replace the copy that is there, or nothing because that copy must be kept.</summary>
public enum InstallState { New, Replaces, Kept }

/// <summary>
/// How a mod of a zip would be installed. <see cref="Mod"/>: the mod under the file and folder name it gets, which are the installed
/// copy's when it replaces one. <see cref="Reason"/>: why it can't be installed, or for a new one what to know first; else null.
/// <see cref="Replaces"/>: the name of the mod it replaces; null when there is none, or only a folder no mod uses.
/// </summary>
public sealed record InstallPlan(InstallState State, ZipMod Mod, string? Reason = null, string? Replaces = null);

/// <summary>Unpacks a mod of a zip into &lt;user dir&gt;/mod/&lt;Folder&gt; and writes &lt;File&gt;.mod beside it. It never approves code.</summary>
public static partial class ZipInstaller
{
    const string StagingPrefix = ".faz_install_", Fresh = "new", Old = "old", LockFile = ".lock";

    /// <summary>
    /// The copy to replace is the mod with the same descriptor file, else the local one with the same name: Stellaris loads neither of
    /// two mods that share a name. It stays where it is, whatever the zip calls its file and folder. A developer's own copy is kept: a
    /// folder with a git repository in it, one that is a link, or a mod whose descriptor points outside the Stellaris mod folder. So is a
    /// folder that belongs to another mod. <paramref name="library"/>: the installed mods, when they were just read.
    /// </summary>
    public static InstallPlan PlanFor(ZipMod mod, string userDir, IReadOnlyList<InstalledMod>? library = null)
    {
        var modDir = ModDir(userDir);
        var (_, descriptor) = Targets(mod, modDir);
        library ??= ModLibrary.Scan(userDir);
        InstallPlan Keep(string reason) => new(InstallState.Kept, mod, reason);

        var installed = library.FirstOrDefault(m => Same(m.DescriptorRel, $"mod/{mod.File}.mod"));
        if (installed is null && File.Exists(descriptor)) return Keep($"{descriptor} can't be read");
        string? warning = null;
        if (installed is null)
        {
            var twins = library.Where(m => Same(m.Name.Trim(), mod.Name.Trim())).ToList();
            installed = twins.FirstOrDefault(m => m.Source == ModSource.Local);
            if (installed is null && twins.Count > 0)
                warning = "you have it from the Workshop too, and Stellaris loads neither of two mods with the same name. After installing, click Apply on the Mods tab to choose one";
        }

        var target = mod;
        var used = "";
        if (installed is not null)
        {
            used = Path.TrimEndingDirectorySeparator(installed.ContentPath);
            // A path that leads nowhere (from another PC, say) is no copy to keep: installing repairs it.
            if ((Directory.Exists(used) || File.Exists(used)) && !IsInside(used, modDir))
                return Keep($"your copy is in {used}, outside the Stellaris mod folder");
            target = mod with
            {
                File = Path.GetFileNameWithoutExtension(installed.DescriptorRel),
                Folder = Directory.Exists(used) && Same(Path.GetDirectoryName(used)!, modDir) ? Path.GetFileName(used) : mod.Folder,
            };
        }
        if (AddonMod.IsAddon($"mod/{target.File}.mod") || AddonMod.IsAddon($"mod/{target.Folder}.mod")) return Keep("the manager makes that mod itself");

        var (folder, _) = Targets(target, modDir);
        var owner = Same(used, folder) ? null : library.FirstOrDefault(m => !ReferenceEquals(m, installed) && Overlap(m.ContentPath, folder));
        if (owner is not null) return Keep($"the folder {folder} belongs to your mod \"{owner.Name}\"");
        foreach (var f in new[] { folder, used }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (new DirectoryInfo(f).LinkTarget is { } link) return Keep($"{f} is a link to {link}");
            if (HasRepository(f)) return Keep($"your copy in {f} is a git repository");
        }
        return installed is not null || Directory.Exists(folder)
            ? new(InstallState.Replaces, target, null, installed?.Name)
            : new(InstallState.New, target, warning);
    }

    /// <summary>
    /// Installs the mod as <see cref="PlanFor"/> says. The new copy is unpacked completely beside the old one first and then swapped in, so
    /// when anything fails the old one is still there and working. The old folder is given to <paramref name="recycle"/>. Returns a note
    /// to show (the old copy could not be recycled, and where it is), or null.
    /// </summary>
    /// <exception cref="InvalidOperationException">The copy that is there must be kept; nothing was changed.</exception>
    /// <exception cref="InvalidDataException">The zip is damaged or no longer the one that was read.</exception>
    public static string? Install(string zipPath, ZipMod mod, string userDir, Action<string> recycle, IReadOnlyList<InstalledMod>? library = null)
    {
        var plan = PlanFor(mod, userDir, library);
        if (plan.State == InstallState.Kept) throw new InvalidOperationException(plan.Reason);
        mod = plan.Mod;
        var modDir = ModDir(userDir);
        var (folder, descriptor) = Targets(mod, modDir);
        // In the mod folder itself, so the swap is a rename; the game only looks at *.mod files there.
        var staging = Path.Combine(modDir, StagingPrefix + Guid.NewGuid().ToString("N"));
        var (fresh, old) = (Path.Combine(staging, Fresh), Path.Combine(staging, Old, mod.Folder));
        FileStream? inUse = null;
        try
        {
            Directory.CreateDirectory(staging);
            inUse = new FileStream(Path.Combine(staging, LockFile), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            Unpack(zipPath, mod.Prefix, fresh);
            Swap(fresh, folder, old, () => AtomicFile.WriteAllText(descriptor, DescriptorFor(mod)));
            return Directory.Exists(old) ? Recycled(old, recycle) : null;
        }
        finally
        {
            inUse?.Dispose();
            // An old copy that could be neither put back nor recycled stays where the message says it is.
            if (!Directory.Exists(old)) TryDelete(staging);
        }
    }

    /// <summary>
    /// At start: undoes installs that were cut off because the manager was closed or crashed. An old copy that was already taken out goes
    /// back, and what was unpacked is deleted. Installs still running in another manager are left alone, and so is an old copy that only
    /// could not be recycled: the user was told where it is.
    /// </summary>
    public static void CleanUp(string userDir)
    {
        var modDir = ModDir(userDir);
        if (!Directory.Exists(modDir)) return;
        foreach (var staging in Directory.GetDirectories(modDir, StagingPrefix + "*"))
        {
            try
            {
                if (IsLocked(Path.Combine(staging, LockFile))) continue;
                var (fresh, old) = (Path.Combine(staging, Fresh), Path.Combine(staging, Old));
                if (Directory.Exists(fresh)) // gone once the new copy is in place
                {
                    foreach (var folder in Directory.Exists(old) ? Directory.GetDirectories(old) : [])
                    {
                        var home = Path.Combine(modDir, Path.GetFileName(folder));
                        if (!Directory.Exists(home)) Directory.Move(folder, home);
                    }
                    Directory.Delete(fresh, true);
                }
                if (!Directory.Exists(old) || !Directory.EnumerateFileSystemEntries(old).Any()) Directory.Delete(staging, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next start tries again
        }
    }

    static bool IsLocked(string file)
    {
        if (!File.Exists(file)) return false;
        try
        {
            using var _ = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (FileNotFoundException) { return false; }
        catch (IOException) { return true; }
    }

    static string ModDir(string userDir) => Path.GetFullPath(Path.Combine(userDir, "mod"));

    static (string Folder, string Descriptor) Targets(ZipMod mod, string modDir) =>
        (Contained(modDir, mod.Folder), Contained(modDir, mod.File + ".mod"));

    static string Contained(string dir, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(dir, relative));
        return IsInside(full, dir) ? full : throw new InvalidDataException($"This zip was refused: \"{relative}\" is not a name Windows can use.");
    }

    static bool IsInside(string path, string dir) => path.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Whether one of the two is the other or lies in it.
    static bool Overlap(string a, string b)
    {
        a = Path.TrimEndingDirectorySeparator(a);
        return a.Length > 0 && (Same(a, b) || IsInside(a, b) || IsInside(b, a));
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static bool HasRepository(string folder) =>
        // .git is usually hidden, which the default options would skip.
        Directory.EnumerateFileSystemEntries(folder, ".git", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }).Any();

    static void Unpack(string zipPath, string prefix, string target)
    {
        Directory.CreateDirectory(target);
        using var zip = ModZip.Open(zipPath);
        foreach (var (path, entry) in ModZip.Files(zip))
        {
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var relative = path[prefix.Length..];
            if (IgnoredPaths.IsIgnored(relative)) continue;
            var file = Contained(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            entry.ExtractToFile(file, overwrite: true);
        }
    }

    // Old out, new in, then the descriptor; each step is undone when a later one fails.
    static void Swap(string fresh, string folder, string old, Action writeDescriptor)
    {
        var hadOld = Directory.Exists(folder);
        if (hadOld)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(old)!);
            Move(folder, old);
        }
        try
        {
            Move(fresh, folder);
            try { writeDescriptor(); }
            catch
            {
                Move(folder, fresh);
                throw;
            }
        }
        catch (Exception e) when (hadOld)
        {
            try { Move(old, folder); }
            catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"{e.Message} Your old copy could not be put back either. It is in {old}.", e);
            }
            throw;
        }
    }

    // A virus scanner looking at files that were just unpacked can hold them for a moment, so try for a second before giving up.
    static void Move(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 6) { Thread.Sleep(200); }
        }
    }

    static string? Recycled(string old, Action<string> recycle)
    {
        string problem;
        try
        {
            recycle(old);
            if (!Directory.Exists(old)) return null;
            problem = "it is still there";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { problem = e.Message.TrimEnd('.'); }
        return $"The old copy could not be moved to the Recycle Bin ({problem}). It is in {old}.";
    }

    static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // The zip's own descriptor, everything in it kept, but pointing at the folder it is installed to: its path may be from another PC.
    static string DescriptorFor(ZipMod mod)
    {
        var text = InlinePath().Replace(PathLine().Replace(mod.DescriptorText, ""), "").TrimEnd();
        return $"{text}\npath=\"mod/{mod.Folder}\"\n";
    }

    [GeneratedRegex(@"^[ \t]*(?:path|archive)[ \t]*=[ \t]*(?:""[^""\r\n]*""|[^\s""{}]+)[ \t]*\r?(?:\n|\z)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex PathLine();

    // The same with something else on its line. "replace_path" is another setting.
    [GeneratedRegex(@"(?<!\w)(?:path|archive)[ \t]*=[ \t]*""[^""]*""", RegexOptions.IgnoreCase)]
    private static partial Regex InlinePath();
}
