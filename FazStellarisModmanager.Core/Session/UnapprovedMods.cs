using FazStellarisModmanager.Core.Diff;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Native;

namespace FazStellarisModmanager.Core.Session;

/// <summary>Tells a host mod this PC lacks from one that is installed here and only off because its code isn't approved.</summary>
public static class UnapprovedMods
{
    /// <summary>
    /// The keys (as the host names them) of the diff's Missing mods that are in <paramref name="library"/>, paired as Match host pairs
    /// them (key, Workshop id, name), and wait for approval.
    /// </summary>
    public static IReadOnlySet<string> In(DiffResult diff, IReadOnlyList<InstalledMod> library, IReadOnlyList<NativeApproval> approvals, bool userDirIsDefault)
    {
        var taken = diff.Mods
            .Where(u => u.Status is UnitStatus.Ok or UnitStatus.ContentMismatch)
            .Select(u => u.MineKey ?? u.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = diff.Mods.Where(u => u.Status == UnitStatus.Missing).ToList();
        var free = library.Where(m => !taken.Contains(m.Key)).ToList();
        return ModMatcher.Pair(missing, free, ModIdentity.Of, ModIdentity.Of, [MatchKind.Key, MatchKind.WorkshopId, MatchKind.Name])
            .Where(p => NativeCheck.StatusOf(p.Mine, approvals, userDirIsDefault).Status == NativeStatus.NeedsApproval)
            .Select(p => p.Target.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The names of my mods that are on in the game and in the host's list, but whose code waits for approval because it changed after the
    /// last Apply: the files may match the host's, yet the game would run them without their code.
    /// </summary>
    public static IReadOnlyList<string> On(DiffResult diff, IReadOnlyList<InstalledMod> library, IReadOnlyList<NativeApproval> approvals, bool userDirIsDefault)
    {
        var on = diff.Mods
            .Where(u => u.Status is UnitStatus.Ok or UnitStatus.ContentMismatch)
            .Select(u => u.MineKey ?? u.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return library.Where(m => on.Contains(m.Key) && NativeCheck.StatusOf(m, approvals, userDirIsDefault).Status == NativeStatus.NeedsApproval).Select(m => m.Name).ToList();
    }
}
