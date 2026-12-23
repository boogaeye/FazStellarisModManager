using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Snapshots;

namespace FazStellarisModmanager.Core.Install;

/// <summary>
/// A mod found in a zip. <see cref="File"/> is its descriptor's name without ".mod", <see cref="Folder"/> its content folder's; both keep
/// the names they have in the zip. <see cref="Prefix"/> is where the content is in the zip ("wrap/x/", or "" for the whole zip).
/// <see cref="HasCode"/>: it carries a program for the native loader.
/// </summary>
public sealed record ZipMod(string File, string Folder, string Name, string? Version, bool HasCode, string Prefix, string DescriptorText);

/// <summary>
/// What a zip holds. <see cref="Skipped"/>: mods that are never installed from a zip, each as "name (reason)".
/// <see cref="OtherFiles"/>: how many files belong to no mod (a README, files for the game folder).
/// </summary>
public sealed record ZipContents(string ZipPath, IReadOnlyList<ZipMod> Mods, IReadOnlyList<string> Skipped, int OtherFiles);

public static partial class ModZip
{
    const string InnerDescriptor = "descriptor.mod";
    const long MaxDescriptor = 1 << 20;
    static readonly StringComparison Ci = StringComparison.OrdinalIgnoreCase;

    /// <summary>
    /// Finds the mods of a zip, at any depth: x.mod beside the folder its path names (or a folder x), and folders with a descriptor.mod of
    /// their own, the whole zip included. Nothing inside a mod counts as another mod.
    /// </summary>
    /// <exception cref="InvalidDataException">It is not a zip, holds no mod, or a path in it is not safe to unpack; the message says which.</exception>
    public static ZipContents Read(string zipPath)
    {
        using var zip = Open(zipPath);
        var entries = Files(zip);
        var files = entries.Where(e => !IgnoredPaths.IsIgnored(e.Path)).ToList();
        var folders = new HashSet<string>(files.SelectMany(e => Parents(e.Path)), StringComparer.OrdinalIgnoreCase);

        var mods = new List<ZipMod>();
        var skipped = new List<string>();
        var claimed = new List<string>();     // the content folders of the mods found so far, skipped ones included
        var descriptors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool InMod(string path) => claimed.Any(c => path.StartsWith(c, Ci));

        void Add(string file, string folder, string prefix, string text)
        {
            var d = ModDescriptor.Parse(text);
            var name = d.Name ?? file;
            claimed.Add(prefix);
            if (WhyNever(file) is { } why) skipped.Add($"{name} ({why})");
            else if (mods.Any(m => m.File.Equals(file, Ci) || m.Folder.Equals(folder, Ci))) skipped.Add($"{name} (another mod in the zip has the same file or folder name)");
            else mods.Add(new ZipMod(file, folder, name, d.Version, files.Any(e => e.Path.Equals($"{prefix}{NativeManifest.Folder}/{NativeManifest.FileName}", Ci)), prefix, text));
        }

        // From the outside in, so a mod that ships others (a compat folder, a collection's parts) is one mod. At the same level x.mod goes
        // before descriptor.mod: a folder of mods stays several mods.
        var outsideIn = files.Where(e => e.Path.EndsWith(".mod", Ci)).OrderBy(e => e.Path.Count(c => c == '/')).ThenBy(e => IsInner(e.Path));
        foreach (var (path, entry) in outsideIn)
        {
            if (InMod(path)) continue;
            if (IsInner(path))
            {
                var root = ParentOf(path);
                if (claimed.Any(c => c.StartsWith(root, Ci))) continue;
                var name = root.Length == 0 ? NameFromZip(zipPath) : NameOf(root.TrimEnd('/'));
                Add(name, name, root, ReadText(entry));
                continue;
            }
            var text = ReadText(entry);
            var file = NameOf(path)[..^".mod".Length];
            var d = ModDescriptor.Parse(text);
            if (ContentFolders(d.Path, file).Select(c => ParentOf(path) + c + "/").FirstOrDefault(folders.Contains) is not { } prefix)
            {
                // From somebody's whole mod folder: what a Workshop mod's descriptor points at is in their Steam folder.
                if (WhyNever(file) is not { } why) continue;
                descriptors.Add(path);
                skipped.Add($"{d.Name ?? file} ({why})");
                continue;
            }
            descriptors.Add(path);
            Add(file, NameOf(prefix.TrimEnd('/')), prefix, text);
        }
        if (mods.Count == 0 && skipped.Count == 0) throw new InvalidDataException("No mod was found in this zip.");
        return new ZipContents(zipPath, mods, skipped, files.Count(e => !InMod(e.Path) && !descriptors.Contains(e.Path)));
    }

    /// <exception cref="InvalidDataException">The file is not a zip, or it is damaged.</exception>
    internal static ZipArchive Open(string zipPath)
    {
        try { return ZipFile.OpenRead(zipPath); }
        catch (InvalidDataException e) { throw new InvalidDataException("This is not a zip file, or it is damaged.", e); }
    }

    /// <summary>Every file of the zip with its path as segments joined by "/", checked: none can land outside the folder it is unpacked to.</summary>
    /// <exception cref="InvalidDataException">One can, or Windows can't store its name, or the zip has a password.</exception>
    internal static List<(string Path, ZipArchiveEntry Entry)> Files(ZipArchive zip)
    {
        var result = new List<(string, ZipArchiveEntry)>();
        foreach (var e in zip.Entries)
        {
            if (e.IsEncrypted) throw new InvalidDataException("This zip has a password. Unpack it yourself and zip it again without one.");
            var raw = e.FullName.Replace('\\', '/');
            var parts = raw.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").ToList();
            if (raw.StartsWith('/') || parts.Any(IsUnsafe))
                throw new InvalidDataException($"This zip was refused: \"{e.FullName}\" is not a path that can be unpacked safely.");
            if (parts.Count > 0 && !raw.EndsWith('/')) result.Add((string.Join('/', parts), e));
        }
        return result;
    }

    // ":" (drives, streams) is among the invalid characters. Windows drops dots and spaces at the end, which can turn ".. " into "..".
    static bool IsUnsafe(string part) => part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part[^1] is '.' or ' ';

    // Where x.mod's content may be, beside it: what its path names below "mod/", that folder alone, or a folder called x.
    static IEnumerable<string> ContentFolders(string? path, string file)
    {
        if (path is not null)
        {
            var p = "/" + path.Replace('\\', '/').Trim('/');
            if (p.LastIndexOf("/mod/", Ci) is >= 0 and var at) yield return p[(at + "/mod/".Length)..];
            yield return NameOf(p);
        }
        yield return file;
    }

    // "My Mod (1).zip" is the same mod downloaded twice, not another one.
    static string NameFromZip(string zipPath)
    {
        var name = Path.GetFileNameWithoutExtension(zipPath).TrimEnd('.', ' ');
        var plain = CopyNumber().Replace(name, "").TrimEnd('.', ' ');
        return plain.Length > 0 ? plain : name.Length > 0 ? name : "mod";
    }

    [GeneratedRegex(@"\s*\(\d+\)$")]
    private static partial Regex CopyNumber();

    // Why a mod with this file name is not installed from any zip, or null.
    static string? WhyNever(string file) =>
        file.StartsWith("ugc_", Ci) ? "a Workshop mod: get it from Steam"
        : AddonMod.IsAddon($"mod/{file}.mod") ? "the manager makes it itself"
        : null;

    static bool IsInner(string path) => NameOf(path).Equals(InnerDescriptor, Ci);

    static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    // "a/b/c.txt" -> "a/b/"; "c.txt" -> "".
    static string ParentOf(string path) => path[..(path.LastIndexOf('/') + 1)];

    static IEnumerable<string> Parents(string path)
    {
        for (var i = path.IndexOf('/'); i >= 0; i = path.IndexOf('/', i + 1)) yield return path[..(i + 1)];
    }

    static string ReadText(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxDescriptor) throw new InvalidDataException($"This zip was refused: \"{entry.FullName}\" is too large for a mod descriptor.");
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
