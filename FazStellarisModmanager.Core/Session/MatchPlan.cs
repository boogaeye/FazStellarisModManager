using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Diff;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Snapshots;

namespace FazStellarisModmanager.Core.Session;

/// <summary>
/// What "Match host" does on this machine, and what it could not fix. NeedsWorkshopSwitch: my local copy of the host's
/// Workshop item differs, so the item itself should be downloaded. SwitchedToWorkshop: host Workshop mods for which my
/// installed Workshop item replaced the copy the diff paired (the UnitDiff still names that copy in MineName).
/// </summary>
public sealed record MatchPlan(
    ModList ToApply,
    List<ModListEntry> NeedsWorkshopInstall,
    List<ModListEntry> NeedsManualInstall,
    List<UnitDiff> NeedsWorkshopUpdate,
    List<UnitDiff> NeedsWorkshopSwitch,
    List<UnitDiff> DiffersLocally,
    List<UnitDiff> NeedsDlc,
    List<UnitDiff> SwitchedToWorkshop)
{
    /// <summary>The mods of <see cref="ToApply"/> that Apply kept out of the game because their code may not run (see <see cref="ApplyResult.NativeOff"/>).</summary>
    public IReadOnlyList<NativeModStatus> NativeOff { get; init; } = [];

    /// <summary>NeedsDlc is for information and does not count, as in <see cref="DiffResult.IsMatch"/>.</summary>
    public bool IsComplete =>
        NeedsWorkshopInstall.Count == 0 && NeedsManualInstall.Count == 0 && NeedsWorkshopUpdate.Count == 0
        && NeedsWorkshopSwitch.Count == 0 && DiffersLocally.Count == 0 && NativeOff.Count == 0;

    /// <summary>
    /// The host list restricted to mods installed here (in the host order, pointing at this machine descriptors),
    /// plus the host disabled DLCs and any DLC installed here that the host does not use.
    /// Each host mod uses my paired mod (by key, Workshop id, name or files), except that a mod I have installed under
    /// the host's exact key beats a copy the diff paired. Unpaired host mods with a Workshop id need a Workshop install,
    /// others a manual one. Content mismatches need a Workshop update when my mod is the Workshop item, a switch to the
    /// Workshop item when only the host's mod is, otherwise local attention. DLCs the host has and this PC lacks are
    /// reported in NeedsDlc.
    /// Faz Addons is left out on both sides (the host list entry and every diff unit whose Key or MineKey it is): Apply builds it from
    /// the effective addon settings, the host's for a player, so it never needs an install or local attention.
    /// <paramref name="hostList"/> and <paramref name="diff"/> must come from the same host target.
    /// </summary>
    public static MatchPlan Create(ModList hostList, DiffResult diff, IReadOnlyList<InstalledMod> library, MachineSnapshot mine)
    {
        var byKey = new Dictionary<string, InstalledMod>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in library) byKey.TryAdd(m.Key, m);

        var mods = diff.Mods.Where(u => !AddonMod.IsAddonKey(u.Key) && !AddonMod.IsAddonKey(u.MineKey)).ToList();

        // My partner for each host mod: first the pairing the diff made (enabled mods, using files too), then a pairing
        // against my whole library (installed but not enabled) by key, Workshop id or name.
        var hostEntries = hostList.Mods
            .Where(e => !AddonMod.IsAddonKey(e.Key) && !AddonMod.IsAddon(e.DescriptorRel))
            .DistinctBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var partner = new Dictionary<string, InstalledMod>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in mods)
            if (u.Status is (UnitStatus.Ok or UnitStatus.ContentMismatch) && u.MineKey is { } mineKey && byKey.TryGetValue(mineKey, out var paired))
                partner.TryAdd(u.Key, paired);
        var taken = new HashSet<string>(partner.Values.Select(i => i.Key), StringComparer.OrdinalIgnoreCase);

        // The diff paired a host mod with a copy (other key), but I also have the host's exact mod installed, e.g. the
        // Workshop item itself: use that, it is what the host runs. The copy is freed for the library pairing below.
        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (hostKey, copy) in partner.ToList())
            if (!string.Equals(copy.Key, hostKey, StringComparison.OrdinalIgnoreCase)
                && byKey.TryGetValue(hostKey, out var exact) && !taken.Contains(exact.Key))
            {
                partner[hostKey] = exact;
                taken.Remove(copy.Key);
                taken.Add(exact.Key);
                replaced.Add(hostKey);
            }

        var unpaired = hostEntries.Where(e => !partner.ContainsKey(e.Key)).ToList();
        var free = library.Where(i => !taken.Contains(i.Key)).ToList();
        foreach (var p in ModMatcher.Pair(unpaired, free, ModIdentity.Of, ModIdentity.Of, [MatchKind.Key, MatchKind.WorkshopId, MatchKind.Name]))
            partner.TryAdd(p.Target.Key, p.Mine);

        var apply = new List<ModListEntry>();
        var workshop = new List<ModListEntry>();
        var manual = new List<ModListEntry>();
        foreach (var e in hostEntries)
        {
            if (partner.TryGetValue(e.Key, out var inst)) apply.Add(new ModListEntry(inst.Key, inst.Name, inst.DescriptorRel, inst.RemoteId));
            else if (ModMatcher.WorkshopIdOf(e.Key, e.RemoteId) is not null) workshop.Add(e);
            else manual.Add(e);
        }

        // Host-provided entries are untrusted: keep only well-formed "dlc/<folder>/<file>.dlc" paths. Not limited to
        // DLCs enabled here (mine.Dlcs), or a DLC already disabled on this PC would be dropped and get re-enabled.
        var disabled = hostList.DisabledDlcs
            .Select(d => d.Replace('\\', '/'))
            .Where(IsDlcDescriptor)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var u in diff.Dlcs.Where(d => d.Status == UnitStatus.Extra))
        {
            var dlc = mine.Dlcs.FirstOrDefault(d => string.Equals(d.Key, u.Key, StringComparison.OrdinalIgnoreCase));
            if (dlc is not null && !disabled.Contains(dlc.Descriptor, StringComparer.OrdinalIgnoreCase)) disabled.Add(dlc.Descriptor);
        }

        // A replaced copy's differences no longer apply; the mod used instead was not scanned, the rescan will tell.
        // Mine is the Workshop item: Steam can update it. Only the host's is: switch my local copy to the item. Else local.
        var changed = mods.Where(u => u.Status == UnitStatus.ContentMismatch && !replaced.Contains(u.Key)).ToList();
        var updates = changed.Where(u => ModKeys.WorkshopId(u.MineKey ?? u.Key) is not null).ToList();
        var mineLocal = changed.Where(u => ModKeys.WorkshopId(u.MineKey ?? u.Key) is null).ToList();
        // Replaced pairs (matching or not) whose host mod is the Workshop item: my installed item is used instead of my copy.
        var switched = mods
            .Where(u => u.Status is (UnitStatus.Ok or UnitStatus.ContentMismatch) && replaced.Contains(u.Key) && ModKeys.WorkshopId(u.Key) is not null)
            .ToList();
        return new MatchPlan(
            new ModList(hostList.Name, apply, disabled),
            workshop,
            manual,
            updates,
            mineLocal.Where(u => ModKeys.WorkshopId(u.Key) is not null).ToList(),
            mineLocal.Where(u => ModKeys.WorkshopId(u.Key) is null).ToList(),
            diff.Dlcs.Where(d => d.Status == UnitStatus.Missing).ToList(),
            switched);
    }

    /// <summary>
    /// For a <see cref="DiffersLocally"/> entry: the host's mod and mine are both local copies of one Workshop item, so the
    /// host could share theirs, or both could switch to the Workshop item. My copy's remote id comes from
    /// <paramref name="library"/> (by MineKey).
    /// </summary>
    public static bool HostUsesLocalCopyOfSameItem(UnitDiff u, IReadOnlyList<InstalledMod> library)
    {
        if (ModKeys.WorkshopId(u.Key) is not null || u.MineKey is not { } mineKey || ModKeys.WorkshopId(mineKey) is not null) return false;
        var mine = library.FirstOrDefault(m => string.Equals(m.Key, mineKey, StringComparison.OrdinalIgnoreCase));
        return mine is not null && ModMatcher.WorkshopIdOf(u.Key, u.RemoteId) is { } id && id == ModMatcher.WorkshopIdOf(mine.Key, mine.RemoteId);
    }

    static readonly Regex DlcDescriptor = new(@"^dlc/[^/:*?""<>|]+/[^/:*?""<>|]+\.dlc$", RegexOptions.IgnoreCase);

    static bool IsDlcDescriptor(string path) => path.Length <= 200 && !path.Contains("..") && DlcDescriptor.IsMatch(path);
}
