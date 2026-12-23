using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Lists;

namespace FazStellarisModmanager.Core.Native;

/// <summary>
/// Whether a mod's code may run. Only <see cref="NotNative"/> and <see cref="Ok"/> mods are enabled by Apply; the others are left out of
/// dlc_load.json whole, because a mod's script must not load without its code.
/// </summary>
public enum NativeStatus
{
    /// <summary>No native folder.</summary>
    NotNative,
    /// <summary>The code (dll or C# assembly) is approved.</summary>
    Ok,
    /// <summary>The code is new or has changed since it was approved.</summary>
    NeedsApproval,
    /// <summary>A Workshop mod: Steam updates it silently, so its code is never loaded.</summary>
    Workshop,
    /// <summary>mod.json cannot be used or the code file is missing.</summary>
    Broken,
    /// <summary>The manager uses another user folder than the loader reads.</summary>
    UserDirOverride,
}

/// <summary><see cref="Reason"/>: why the mod is off, as a short phrase ("code not approved"); null for NotNative and Ok.</summary>
public sealed record NativeModStatus(ModListEntry Entry, NativeStatus Status, NativeInfo? Info, string? Reason);

public static class NativeCheck
{
    /// <summary>The loader's test for a Workshop mod: a ugc_ descriptor name, a remote_file_id, or content in Steam's Workshop folder.</summary>
    public static bool IsWorkshop(string descriptorRel, string? remoteId, string contentPath) =>
        Path.GetFileName(descriptorRel.Replace((char)92, '/')).StartsWith("ugc_", StringComparison.OrdinalIgnoreCase)
        || !string.IsNullOrEmpty(remoteId)
        || contentPath.Replace((char)92, '/').Contains("/steamapps/workshop/", StringComparison.OrdinalIgnoreCase);

    /// <summary>The state of one mod, from what is known about it. <paramref name="info"/> null means it has no native folder.</summary>
    public static (NativeStatus Status, string? Reason) StatusOf(string descriptorRel, string? remoteId, string contentPath, NativeInfo? info,
        IEnumerable<NativeApproval> approvals, bool userDirIsDefault) =>
        StatusOf(descriptorRel, IsWorkshop(descriptorRel, remoteId, contentPath), info, approvals, userDirIsDefault);

    static (NativeStatus Status, string? Reason) StatusOf(string descriptorRel, bool workshop, NativeInfo? info,
        IEnumerable<NativeApproval> approvals, bool userDirIsDefault)
    {
        if (info is null) return (NativeStatus.NotNative, null);
        if (!userDirIsDefault) return (NativeStatus.UserDirOverride, "native mods need the default user folder");
        if (workshop) return (NativeStatus.Workshop, "code in Workshop mods is not supported");
        if (info.Manifest is null || info.Sha256 is null) return (NativeStatus.Broken, info.Error ?? "the native folder is broken");
        return NativeApprovals.Allows(approvals, descriptorRel, info.Manifest.CodeFile, info.Sha256)
            ? (NativeStatus.Ok, null)
            : (NativeStatus.NeedsApproval, "code not approved");
    }

    /// <summary><see cref="StatusOf(string, string?, string, NativeInfo?, IEnumerable{NativeApproval}, bool)"/> for a library mod, using the hash taken when the library was scanned.</summary>
    public static (NativeStatus Status, string? Reason) StatusOf(InstalledMod mod, IEnumerable<NativeApproval> approvals, bool userDirIsDefault) =>
        StatusOf(mod.DescriptorRel, mod.RemoteId, mod.ContentPath, mod.Native, approvals, userDirIsDefault);

    /// <summary>
    /// The state of every mod of the list, in list order, read fresh from disk: each descriptor, its native folder and the approvals. It
    /// does not use the library, so it is right even when that was never scanned or is out of date. A descriptor that is missing or
    /// unreadable counts as not native (the game cannot load that mod either).
    /// The descriptors are read with the loader's own rules (<see cref="DescriptorValue"/>), not the manager's script parser, so both
    /// look at the same folder. As in the loader, a mod that is in the list twice, or whose id an earlier mod of the list already uses,
    /// is off the second time.
    /// </summary>
    public static List<NativeModStatus> Check(ModList list, string userDir, bool userDirIsDefault)
    {
        var approvals = NativeApprovals.Load(userDir);
        var result = new List<NativeModStatus>();
        var seenDescriptors = new HashSet<string>(StringComparer.Ordinal);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in list.Mods)
        {
            NativeInfo? info = null;
            var workshop = false;
            try
            {
                var file = Path.GetFullPath(Path.Combine(userDir, entry.DescriptorRel));
                if (File.Exists(file))
                {
                    var text = File.ReadAllText(file);
                    var (path, archive) = (DescriptorValue(text, "path"), DescriptorValue(text, "archive"));
                    workshop = IsWorkshop(entry.DescriptorRel, DescriptorValue(text, "remote_file_id"), path) || IsWorkshop("", null, archive);
                    if (path.Length > 0 && Path.GetFullPath(path, Path.GetFullPath(userDir)) is var folder && Directory.Exists(folder))
                        info = NativeInfo.Read(folder);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            var (status, reason) = StatusOf(entry.DescriptorRel, workshop, info, approvals, userDirIsDefault);
            if (info is not null && status is not (NativeStatus.Workshop or NativeStatus.UserDirOverride))
            {
                if (!seenDescriptors.Add(NativeApprovals.Folded(entry.DescriptorRel)))
                    (status, reason) = (NativeStatus.Broken, "it is in the mod list more than once");
                // Only mods that can end up in the game claim their id: the loader never sees the ones Apply leaves out.
                else if (status is NativeStatus.Ok or NativeStatus.NeedsApproval && !seenIds.Add(info.Manifest!.Id))
                    (status, reason) = (NativeStatus.Broken, $"another mod in the list already uses the id \"{info.Manifest.Id}\"");
            }
            result.Add(new NativeModStatus(entry, status, info, reason));
        }
        return result;
    }

    /// <summary>
    /// The value of a <c>name="value"</c> line of a mod descriptor, or "", found exactly as the loader finds it: the first line that
    /// starts with the name (after spaces or tabs, in that exact case, wherever the line is), with spaces allowed around the = and the
    /// value in quotes on that line.
    /// </summary>
    public static string DescriptorValue(string text, string name)
    {
        bool Blank(int i) => i < text.Length && text[i] is ' ' or (char)9;
        var line = text.StartsWith((char)0xFEFF) ? 1 : 0;
        while (line < text.Length)
        {
            var i = line;
            while (Blank(i)) i++;
            if (string.CompareOrdinal(text, i, name, 0, name.Length) == 0)
            {
                i += name.Length;
                while (Blank(i)) i++;
                if (i < text.Length && text[i] == '=')
                {
                    i++;
                    while (Blank(i)) i++;
                    if (i < text.Length && text[i] == (char)34)
                    {
                        var end = text.IndexOfAny([(char)34, (char)13, (char)10], i + 1);
                        if (end >= 0 && text[end] == (char)34) return text[(i + 1)..end];
                    }
                }
            }
            line = text.IndexOf((char)10, line);
            if (line < 0) break;
            line++;
        }
        return "";
    }
}
