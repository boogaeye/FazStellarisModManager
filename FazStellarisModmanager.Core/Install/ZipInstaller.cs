using System.IO.Compression;
using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.IO;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Snapshots;

namespace FazStellarisModmanager.Core.Install;

/// <summary>What installing a mod would do: add it, replace the copy that is there, or nothing because that copy must be kept.</summary>
public enum InstallState { New, Replaces, Kept }

/// <summary>Unpacks a mod of a zip into &lt;user dir&gt;/mod/&lt;Folder&gt; and writes &lt;File&gt;.mod beside it. It never approves code.</summary>
public static partial class ZipInstaller
{
    /// <summary>
    /// A developer's own copy is kept: a folder with a git repository in it, one that is a link, or a mod whose descriptor points outside
    /// the Stellaris mod folder. The reason is null unless the state is <see cref="InstallState.Kept"/>.
    /// </summary>
    public static (InstallState State, string? Reason) StateOf(ZipMod mod, string userDir)
    {
        var (folder, descriptor) = Targets(mod, userDir);
        var modDir = Path.GetDirectoryName(descriptor)! + Path.DirectorySeparatorChar;
        var used = "";
        if (File.Exists(descriptor))
        {
            try { used = ModLibrary.ResolveContent(userDir, ModDescriptor.Load(descriptor)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (InstallState.Kept, $"{descriptor} can't be read: {e.Message}"); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException) { } // its path is no path: nothing to keep
        }
        // A path that leads nowhere (from another PC, say) is no copy to keep: installing repairs it.
        if ((Directory.Exists(used) || File.Exists(used)) && !used.StartsWith(modDir, StringComparison.OrdinalIgnoreCase))
            return (InstallState.Kept, $"your copy is in {used}, outside the Stellaris mod folder");
        foreach (var f in new[] { folder, used }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (new DirectoryInfo(f).LinkTarget is { } target) return (InstallState.Kept, $"{f} is a link to {target}");
            if (HasRepository(f)) return (InstallState.Kept, $"your copy in {f} is a git repository");
        }
        return (Directory.Exists(folder) || File.Exists(descriptor) ? InstallState.Replaces : InstallState.New, null);
    }

    /// <summary>
    /// Installs the mod. The new copy is unpacked completely beside the old one first and then swapped in, so when anything fails the old
    /// one is still there and working. The old folder is given to <paramref name="recycle"/>. Returns a note to show (the old copy could
    /// not be recycled, and where it is), or null.
    /// </summary>
    /// <exception cref="InvalidOperationException">The copy that is there must be kept (see <see cref="StateOf"/>); nothing was changed.</exception>
    /// <exception cref="InvalidDataException">The zip is damaged or no longer the one that was read.</exception>
    public static string? Install(string zipPath, ZipMod mod, string userDir, Action<string> recycle)
    {
        if (StateOf(mod, userDir) is (InstallState.Kept, var reason)) throw new InvalidOperationException(reason);
        var (folder, descriptor) = Targets(mod, userDir);
        // In the mod folder itself, so the swap is a rename; the game only looks at *.mod files there.
        var staging = Path.Combine(Path.GetDirectoryName(descriptor)!, ".faz_install_" + Guid.NewGuid().ToString("N"));
        var (fresh, old) = (Path.Combine(staging, "new"), Path.Combine(staging, "old", mod.Folder));
        try
        {
            Unpack(zipPath, mod.Prefix, fresh);
            Swap(fresh, folder, old, () => AtomicFile.WriteAllText(descriptor, DescriptorFor(mod)));
            return Directory.Exists(old) ? Recycled(old, recycle) : null;
        }
        finally
        {
            // An old copy that could be neither put back nor recycled stays where the message says it is.
            if (!Directory.Exists(old)) TryDelete(staging);
        }
    }

    static (string Folder, string Descriptor) Targets(ZipMod mod, string userDir)
    {
        var modDir = Path.GetFullPath(Path.Combine(userDir, "mod"));
        return (Contained(modDir, mod.Folder), Contained(modDir, mod.File + ".mod"));
    }

    static string Contained(string dir, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(dir, relative));
        return full.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? full
            : throw new InvalidDataException($"This zip was refused: \"{relative}\" is not a name Windows can use.");
    }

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
