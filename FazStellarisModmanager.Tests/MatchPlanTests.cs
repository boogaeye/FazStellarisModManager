using FazStellarisModmanager.Core.Diff;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Session;
using FazStellarisModmanager.Core.Snapshots;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class MatchPlanTests
{
    static InstalledMod Installed(string key, string rel, string name) =>
        new(key, name, rel, null, null, null, "", key.StartsWith("ugc:") ? ModSource.Workshop : ModSource.Local, []);

    static DiffResult Diff(params UnitDiff[] mods) => new("v", "v", new FileDiff([], [], []), [], mods.ToList(), [], []);

    static UnitDiff Changed(string key) =>
        new(key, key, null, UnitStatus.ContentMismatch, 1, 1, false, null, null, new FileDiff(["f.txt"], [], []));

    [Fact]
    public void Applies_installed_mods_in_host_order_and_reports_missing_ones()
    {
        var host = new ModList("Host list",
        [
            new("ugc:2", "Two", "mod/ugc_2.mod", "2"),
            new("ugc:1", "One", "mod/ugc_1.mod", "1"),
            new("local:b.mod", "B", "mod/b.mod", null),
            new("local:a.mod", "A", "mod/a.mod", null),
        ], ["dlc/dlc001_x/dlc001.dlc"]);
        var library = new[] { Installed("local:a.mod", "mod/a.mod", "My A"), Installed("ugc:1", "mod/ugc_1.mod", "My One") };

        // mine must own the host's disabled DLC, otherwise it is dropped (host DLC names are not trusted).
        var mine = TestSnapshots.Machine("M") with
        {
            Dlcs = [new ModSnapshot("dlc:dlc001", "DLC 1", "dlc/dlc001_x/dlc001.dlc", null, null, null, "", 0, [])],
        };
        var plan = MatchPlan.Create(host, Diff(), library, mine);

        Assert.Equal(new[] { "mod/ugc_1.mod", "mod/a.mod" }, plan.ToApply.Mods.Select(m => m.DescriptorRel));
        Assert.Equal(new[] { "My One", "My A" }, plan.ToApply.Mods.Select(m => m.Name));
        Assert.Equal(new[] { "dlc/dlc001_x/dlc001.dlc" }, plan.ToApply.DisabledDlcs);
        Assert.Equal(new[] { "ugc:2" }, plan.NeedsWorkshopInstall.Select(m => m.Key));
        Assert.Equal(new[] { "local:b.mod" }, plan.NeedsManualInstall.Select(m => m.Key));
        Assert.False(plan.IsComplete);
    }

    [Fact]
    public void Splits_content_mismatches_by_source()
    {
        var host = new ModList("Host list", [new("ugc:1", "One", "mod/ugc_1.mod", "1"), new("local:a.mod", "A", "mod/a.mod", null)], []);
        var library = new[] { Installed("ugc:1", "mod/ugc_1.mod", "One"), Installed("local:a.mod", "mod/a.mod", "A") };

        var plan = MatchPlan.Create(host, Diff(Changed("ugc:1"), Changed("local:a.mod")), library, TestSnapshots.Machine("M"));

        Assert.Equal(new[] { "ugc:1" }, plan.NeedsWorkshopUpdate.Select(u => u.Key));
        Assert.Equal(new[] { "local:a.mod" }, plan.DiffersLocally.Select(u => u.Key));
        Assert.Equal(2, plan.ToApply.Mods.Count);
    }

    [Fact]
    public void Fully_installed_matching_list_is_complete()
    {
        var host = new ModList("Host list", [new("ugc:1", "One", "mod/ugc_1.mod", "1")], []);

        var plan = MatchPlan.Create(host, Diff(), [Installed("UGC:1", "mod/ugc_1.mod", "One")], TestSnapshots.Machine("M"));

        Assert.True(plan.IsComplete);
        Assert.Single(plan.ToApply.Mods);
    }

    [Fact]
    public void Faz_Addons_is_left_to_Apply_and_never_needs_attention()
    {
        // The host list never holds Faz Addons (it is dropped from dlc_load.json), but a host's list is untrusted.
        var host = new ModList("Host list",
        [
            new("local:a.mod", "A", "mod/a.mod", null),
            new("local:b.mod", "B", "mod/b.mod", null),
            new("local:FAZ_ADDONS.mod", "Faz Addons", "mod/faz_addons.mod", null),
        ], []);
        var library = new[] { Installed("local:a.mod", "mod/a.mod", "A"), Installed("local:b.mod", "mod/b.mod", "B") };
        var missing = new UnitDiff("local:faz_addons.mod", "Faz Addons", null, UnitStatus.Missing, 3, null, false, null, null, null);
        var differs = Changed("local:faz_addons.mod");
        // A host mod the diff paired with my Faz Addons (by name): mine is no copy of it, so B is used from my library as usual.
        var pairedWithMine = Changed("local:b.mod") with { MineKey = "local:faz_addons.mod", Match = MatchKind.Name };

        foreach (var diff in new[] { Diff(missing), Diff(differs), Diff(pairedWithMine, missing) })
        {
            var plan = MatchPlan.Create(host, diff, library, TestSnapshots.Machine("M"));

            Assert.True(plan.IsComplete);
            Assert.Empty(plan.NeedsManualInstall);
            Assert.Empty(plan.DiffersLocally);
            Assert.Equal(new[] { "mod/a.mod", "mod/b.mod" }, plan.ToApply.Mods.Select(m => m.DescriptorRel));
        }
    }

    [Fact]
    public void Repeated_host_keys_are_applied_once()
    {
        var host = new ModList("Host list", [new("ugc:1", "One", "mod/ugc_1.mod", "1"), new("UGC:1", "One again", "mod/ugc_1.mod", "1")], []);

        var plan = MatchPlan.Create(host, Diff(), [Installed("ugc:1", "mod/ugc_1.mod", "One")], TestSnapshots.Machine("M"));

        Assert.Single(plan.ToApply.Mods);
    }

    static UnitDiff Dlc(string key, UnitStatus status) => new(key, key, null, status, 1, 1, false, null, null, null);

    [Fact]
    public void Extra_dlcs_here_are_added_to_the_disabled_list()
    {
        var host = new ModList("Host list", [], ["dlc/dlc001_x/dlc001.dlc"]);
        var mine = TestSnapshots.Machine("M") with
        {
            Dlcs =
            [
                new ModSnapshot("dlc:dlc001", "DLC 1", "DLC/dlc001_x/dlc001.dlc", null, null, null, "", 0, []),
                new ModSnapshot("dlc:dlc002", "Extra DLC", "dlc/dlc002_x/dlc002.dlc", null, null, null, "", 0, []),
            ],
        };
        var diff = Diff() with { Dlcs = [Dlc("DLC:dlc002", UnitStatus.Extra)] };

        var plan = MatchPlan.Create(host, diff, [], mine);

        Assert.Equal(new[] { "dlc/dlc001_x/dlc001.dlc", "dlc/dlc002_x/dlc002.dlc" }, plan.ToApply.DisabledDlcs);
    }

    [Fact]
    public void Host_disabled_dlcs_must_be_well_formed_descriptor_paths()
    {
        var host = new ModList("Host list", [],
            ["dlc/evil.dlc", "../../Windows/x.dlc", "dlc/a/../../b.dlc", "C:/x/dlc/a/b.dlc", "dlc/dlc001_x/dlc001.dlc", @"dlc\dlc002_y\dlc002.dlc"]);

        // dlc002 is not enabled here (maybe already disabled): it must still be kept, or applying would re-enable it.
        var plan = MatchPlan.Create(host, Diff(), [], TestSnapshots.Machine("M"));

        Assert.Equal(new[] { "dlc/dlc001_x/dlc001.dlc", "dlc/dlc002_y/dlc002.dlc" }, plan.ToApply.DisabledDlcs);
    }

    [Fact]
    public void Missing_dlcs_are_reported_but_the_plan_is_still_complete()
    {
        var host = new ModList("Host list", [], []);
        var diff = Diff() with { Dlcs = [Dlc("dlc:dlc003", UnitStatus.Missing)] };

        var plan = MatchPlan.Create(host, diff, [], TestSnapshots.Machine("M"));

        Assert.Equal(new[] { "dlc:dlc003" }, plan.NeedsDlc.Select(u => u.Key));
        Assert.True(plan.IsComplete);
    }

    static InstalledMod Inst(string key, string rel, string name, string? remoteId) =>
        new(key, name, rel, remoteId, null, null, "", key.StartsWith("ugc:") ? ModSource.Workshop : ModSource.Local, []);

    [Fact]
    public void Uses_my_copies_and_offers_workshop_installs_for_host_copies_with_a_workshop_id()
    {
        var host = new ModList("H",
        [
            new("ugc:5", "Five", "mod/ugc_5.mod", "5"),
            new("local:hostcopy.mod", "(H) Seven", "mod/hostcopy.mod", "7"),
            new("local:eth.mod", "(H) Ethics Fix", "mod/eth.mod", null),
            new("local:only.mod", "Only host", "mod/only.mod", null),
        ], []);
        var library = new[]
        {
            Inst("local:8cde_1.mod", "mod/8cde_1.mod", "(Mine) Five", "5"),
            Inst("local:mine_eth.mod", "mod/mine_eth.mod", "Ethics Fix", null),
        };

        var plan = MatchPlan.Create(host, Diff(), library, TestSnapshots.Machine("M"));

        Assert.Equal(["local:8cde_1.mod", "local:mine_eth.mod"], plan.ToApply.Mods.Select(m => m.Key));
        Assert.Equal(["mod/8cde_1.mod", "mod/mine_eth.mod"], plan.ToApply.Mods.Select(m => m.DescriptorRel));
        Assert.Equal(["local:hostcopy.mod"], plan.NeedsWorkshopInstall.Select(e => e.Key));
        Assert.Equal(["local:only.mod"], plan.NeedsManualInstall.Select(e => e.Key));
    }

    [Fact]
    public void Differences_need_a_workshop_update_when_mine_is_the_workshop_item_and_a_switch_when_only_the_hosts_is()
    {
        var host = new ModList("H", [new("ugc:5", "Five", "mod/ugc_5.mod", "5"), new("ugc:6", "Six", "mod/ugc_6.mod", "6")], []);
        var library = new[] { Inst("local:copy.mod", "mod/copy.mod", "Five", "5"), Inst("ugc:6", "mod/ugc_6.mod", "Six", "6") };
        var diff = Diff(
            Changed("ugc:5") with { MineKey = "local:copy.mod", Match = MatchKind.WorkshopId, LocalCopyOfWorkshop = true },
            Changed("ugc:6") with { MineKey = "ugc:6" });

        var plan = MatchPlan.Create(host, diff, library, TestSnapshots.Machine("M"));

        Assert.Equal(["local:copy.mod", "ugc:6"], plan.ToApply.Mods.Select(m => m.Key));
        Assert.Equal(["ugc:6"], plan.NeedsWorkshopUpdate.Select(u => u.Key));
        Assert.Equal([5UL], plan.NeedsWorkshopSwitch.Select(u => ModKeys.WorkshopId(u.Key)));
        Assert.Empty(plan.DiffersLocally);
        Assert.Empty(plan.SwitchedToWorkshop);
        Assert.False(plan.IsComplete);
    }

    [Fact]
    public void A_switch_alone_makes_the_plan_incomplete()
    {
        var host = new ModList("H", [new("ugc:5", "Five", "mod/ugc_5.mod", "5")], []);
        var library = new[] { Inst("local:copy.mod", "mod/copy.mod", "Five", "5") };
        var diff = Diff(Changed("ugc:5") with { MineKey = "local:copy.mod", Match = MatchKind.WorkshopId, LocalCopyOfWorkshop = true });

        var plan = MatchPlan.Create(host, diff, library, TestSnapshots.Machine("M"));

        Assert.Equal(["ugc:5"], plan.NeedsWorkshopSwitch.Select(u => u.Key));
        Assert.Empty(plan.DiffersLocally);
        Assert.Empty(plan.NeedsWorkshopUpdate);
        Assert.False(plan.IsComplete);
    }

    [Fact]
    public void Local_copies_on_both_sides_of_one_workshop_item_differ_locally()
    {
        var host = new ModList("H", [new("local:hostcopy.mod", "(H) Seven", "mod/hostcopy.mod", "7")], []);
        var library = new[] { Inst("local:mine.mod", "mod/mine.mod", "(Mine) Seven", "7") };
        var diff = Diff(Changed("local:hostcopy.mod") with { RemoteId = "7", MineKey = "local:mine.mod", Match = MatchKind.WorkshopId });

        var plan = MatchPlan.Create(host, diff, library, TestSnapshots.Machine("M"));

        Assert.Equal(["local:hostcopy.mod"], plan.DiffersLocally.Select(u => u.Key));
        Assert.Empty(plan.NeedsWorkshopSwitch);
        Assert.Empty(plan.NeedsWorkshopUpdate);
    }

    [Fact]
    public void The_host_uses_a_local_copy_too_only_when_both_sides_are_local_copies_of_one_workshop_item()
    {
        var library = new[]
        {
            Inst("local:mine7.mod", "mod/mine7.mod", "Seven", "7"), Inst("local:mine8.mod", "mod/mine8.mod", "Eight", "8"),
            Inst("local:plain.mod", "mod/plain.mod", "Plain", null), Inst("ugc:7", "mod/ugc_7.mod", "Seven", "7"),
        };
        UnitDiff HostCopy(string? mineKey) => Changed("local:hostcopy.mod") with { RemoteId = "7", MineKey = mineKey };

        Assert.True(MatchPlan.HostUsesLocalCopyOfSameItem(HostCopy("LOCAL:mine7.mod"), library));
        Assert.False(MatchPlan.HostUsesLocalCopyOfSameItem(HostCopy("local:mine8.mod"), library)); // another item
        Assert.False(MatchPlan.HostUsesLocalCopyOfSameItem(HostCopy("local:plain.mod"), library)); // mine has no Workshop id
        Assert.False(MatchPlan.HostUsesLocalCopyOfSameItem(HostCopy("ugc:7"), library)); // mine is the Workshop item
        Assert.False(MatchPlan.HostUsesLocalCopyOfSameItem(HostCopy("local:gone.mod"), library)); // not installed any more
        Assert.False(MatchPlan.HostUsesLocalCopyOfSameItem(HostCopy(null), library));
        Assert.False(MatchPlan.HostUsesLocalCopyOfSameItem(Changed("ugc:7") with { MineKey = "local:mine7.mod" }, library)); // the host's is the item
    }

    [Fact]
    public void A_host_local_copy_paired_with_my_workshop_item_still_needs_a_workshop_update()
    {
        var host = new ModList("H", [new("local:hostcopy.mod", "(H) Nine", "mod/hostcopy.mod", "9")], []);
        var library = new[] { Inst("ugc:9", "mod/ugc_9.mod", "Nine", "9") };
        var diff = Diff(Changed("local:hostcopy.mod") with
        {
            RemoteId = "9", MineKey = "ugc:9", Match = MatchKind.WorkshopId, LocalCopyOfWorkshop = true,
        });

        var plan = MatchPlan.Create(host, diff, library, TestSnapshots.Machine("M"));

        Assert.Equal(["local:hostcopy.mod"], plan.NeedsWorkshopUpdate.Select(u => u.Key));
        Assert.Empty(plan.NeedsWorkshopSwitch);
        Assert.Empty(plan.DiffersLocally);
    }

    [Fact]
    public void Once_the_hosts_workshop_item_is_installed_the_plan_switches_to_it()
    {
        var host = new ModList("H", [new("ugc:5", "Five", "mod/ugc_5.mod", "5")], []);
        var copy = Inst("local:8cde_5.mod", "mod/8cde_5.mod", "Five", "5");
        var diff = Diff(Changed("ugc:5") with
        {
            MineKey = "local:8cde_5.mod", MineName = "(Mine) Five", Match = MatchKind.WorkshopId, LocalCopyOfWorkshop = true,
        });
        var before = MatchPlan.Create(host, diff, [copy], TestSnapshots.Machine("M"));

        // The downloaded item got its mod/ugc_5.mod; the diff (of my enabled mods) still pairs the host's item with my copy.
        var after = MatchPlan.Create(host, diff, [copy, Inst("ugc:5", "mod/ugc_5.mod", "Five", "5")], TestSnapshots.Machine("M"));

        Assert.Equal(["ugc:5"], before.NeedsWorkshopSwitch.Select(u => u.Key));
        Assert.Empty(before.SwitchedToWorkshop);
        Assert.Equal(["mod/ugc_5.mod"], after.ToApply.Mods.Select(m => m.DescriptorRel));
        var switched = Assert.Single(after.SwitchedToWorkshop);
        Assert.Equal(("ugc:5", "(Mine) Five"), (switched.Key, switched.MineName));
        Assert.Empty(after.NeedsWorkshopSwitch);
        Assert.Empty(after.DiffersLocally);
        Assert.True(after.IsComplete);
    }

    static UnitDiff Same(string key, string mineKey, MatchKind match) =>
        new(key, key, null, UnitStatus.Ok, 1, 1, false, null, null, null, mineKey, match);

    [Fact]
    public void The_diff_partner_is_used_even_without_a_shared_workshop_id_or_name()
    {
        var host = new ModList("H", [new("local:a.mod", "Foo", "mod/a.mod", null)], []);
        var library = new[] { Inst("local:b.mod", "mod/b.mod", "Bar", null) };

        var plan = MatchPlan.Create(host, Diff(Same("local:a.mod", "local:b.mod", MatchKind.Files)), library, TestSnapshots.Machine("M"));

        Assert.Equal(["mod/b.mod"], plan.ToApply.Mods.Select(m => m.DescriptorRel));
        Assert.Empty(plan.NeedsManualInstall);
    }

    [Fact]
    public void A_mod_the_diff_gave_to_one_host_mod_is_not_reused_for_another()
    {
        var host = new ModList("H", [new("local:h1.mod", "One", "mod/h1.mod", null), new("local:h2.mod", "Shared", "mod/h2.mod", null)], []);
        var library = new[] { Inst("local:x.mod", "mod/x.mod", "Shared", null) };

        var plan = MatchPlan.Create(host, Diff(Same("local:h1.mod", "local:x.mod", MatchKind.Files)), library, TestSnapshots.Machine("M"));

        Assert.Equal(["local:x.mod"], plan.ToApply.Mods.Select(m => m.Key));
        Assert.Equal(["local:h2.mod"], plan.NeedsManualInstall.Select(e => e.Key));
    }

    [Fact]
    public void My_installed_workshop_item_beats_the_copy_the_diff_paired()
    {
        var host = new ModList("H", [new("ugc:5", "Five", "mod/ugc_5.mod", "5"), new("ugc:6", "Six", "mod/ugc_6.mod", "6")], []);
        var library = new[]
        {
            Inst("local:copy5.mod", "mod/copy5.mod", "Five", "5"), Inst("ugc:5", "mod/ugc_5.mod", "Five", "5"),
            Inst("local:copy6.mod", "mod/copy6.mod", "Six", "6"), Inst("ugc:6", "mod/ugc_6.mod", "Six", "6"),
        };
        var diff = Diff(
            Same("ugc:5", "local:copy5.mod", MatchKind.WorkshopId) with { LocalCopyOfWorkshop = true },
            Changed("ugc:6") with { MineKey = "local:copy6.mod", Match = MatchKind.WorkshopId, LocalCopyOfWorkshop = true });

        var plan = MatchPlan.Create(host, diff, library, TestSnapshots.Machine("M"));

        Assert.Equal(["ugc:5", "ugc:6"], plan.ToApply.Mods.Select(m => m.Key));
        Assert.Equal(["mod/ugc_5.mod", "mod/ugc_6.mod"], plan.ToApply.Mods.Select(m => m.DescriptorRel));
        // The copy's differences no longer apply: the Workshop item's files were not compared.
        Assert.Empty(plan.DiffersLocally);
        Assert.Empty(plan.NeedsWorkshopUpdate);
        Assert.Empty(plan.NeedsWorkshopSwitch);
        // Matching and differing copies both count as switched.
        Assert.Equal(["ugc:5", "ugc:6"], plan.SwitchedToWorkshop.Select(u => u.Key));
    }

    [Fact]
    public void Replacing_a_copy_of_a_host_local_mod_is_not_a_workshop_switch()
    {
        var host = new ModList("H", [new("local:a.mod", "A", "mod/a.mod", null)], []);
        var library = new[] { Inst("local:b.mod", "mod/b.mod", "A", null), Inst("local:a.mod", "mod/a.mod", "A", null) };

        var plan = MatchPlan.Create(host, Diff(Same("local:a.mod", "local:b.mod", MatchKind.Name)), library, TestSnapshots.Machine("M"));

        Assert.Equal(["mod/a.mod"], plan.ToApply.Mods.Select(m => m.DescriptorRel));
        Assert.Empty(plan.SwitchedToWorkshop);
    }

    [Fact]
    public void A_mod_with_the_host_key_is_not_preferred_when_another_host_mod_has_it()
    {
        var host = new ModList("H", [new("local:a.mod", "A", "mod/a.mod", null), new("local:b.mod", "B", "mod/b.mod", null)], []);
        var library = new[] { Inst("local:b.mod", "mod/b.mod", "Other", null), Inst("local:c.mod", "mod/c.mod", "B", null) };
        var diff = Diff(Same("local:a.mod", "local:b.mod", MatchKind.Files), Same("local:b.mod", "local:c.mod", MatchKind.Name));

        var plan = MatchPlan.Create(host, diff, library, TestSnapshots.Machine("M"));

        Assert.Equal(["local:b.mod", "local:c.mod"], plan.ToApply.Mods.Select(m => m.Key));
    }
}
