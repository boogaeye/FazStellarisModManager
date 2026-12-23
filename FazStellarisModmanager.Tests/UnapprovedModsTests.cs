using FazStellarisModmanager.Core.Diff;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Session;

namespace FazStellarisModmanager.Tests;

public class UnapprovedModsTests
{
    static readonly string Sha = new('a', 64);

    static InstalledMod Native(string file, string name, string? remoteId = null) =>
        new("local:" + file, name, "mod/" + file, remoteId, null, null, "", ModSource.Local, [],
            Native: new NativeInfo(new NativeManifest("nat", name, "nat.dll", null, null, null, null, [], []), null, "nat.dll", Sha, true));

    static DiffResult Diff(params UnitDiff[] mods) => new("v", "v", new FileDiff([], [], []), [], mods.ToList(), [], []);

    static UnitDiff Unit(string key, string name, UnitStatus status, string? mineKey = null) =>
        new(key, name, null, status, 1, null, false, null, null, null, mineKey);

    [Fact]
    public void A_missing_mod_that_is_installed_but_not_approved_is_found()
    {
        var found = UnapprovedMods.In(Diff(Unit("local:nat.mod", "Nat", UnitStatus.Missing)), [Native("nat.mod", "Nat")], [], true);

        Assert.Equal(["local:nat.mod"], found);
    }

    [Fact]
    public void My_copy_under_another_file_name_gives_the_hosts_key()
    {
        var found = UnapprovedMods.In(Diff(Unit("local:nat.mod", "Nat", UnitStatus.Missing)), [Native("other.mod", "Nat")], [], true);

        Assert.Equal(["local:nat.mod"], found);
    }

    [Fact]
    public void Approved_absent_workshop_and_paired_mods_are_not_found()
    {
        var missing = Diff(Unit("local:nat.mod", "Nat", UnitStatus.Missing));

        Assert.Empty(UnapprovedMods.In(missing, [Native("nat.mod", "Nat")], [new NativeApproval("mod/nat.mod", "nat.dll", Sha)], true));
        Assert.Empty(UnapprovedMods.In(missing, [], [], true));
        Assert.Empty(UnapprovedMods.In(missing, [Native("nat.mod", "Nat", remoteId: "123")], [], true));
        // The one copy I have is already the partner of another host mod.
        Assert.Empty(UnapprovedMods.In(
            Diff(Unit("local:nat.mod", "Nat", UnitStatus.Missing), Unit("local:x.mod", "Nat", UnitStatus.Ok, "local:mine.mod")),
            [Native("mine.mod", "Nat")], [], true));
    }

    [Fact]
    public void A_matching_mod_whose_code_changed_since_it_was_approved_is_found()
    {
        var diff = Diff(Unit("local:nat.mod", "Nat", UnitStatus.Ok, "local:mine.mod"), Unit("local:gone.mod", "Gone", UnitStatus.Missing));
        InstalledMod[] library = [Native("mine.mod", "Nat"), Native("gone.mod", "Gone"), Native("other.mod", "Other")];

        Assert.Equal(["Nat"], UnapprovedMods.On(diff, library, [], true));
        Assert.Empty(UnapprovedMods.On(diff, library, [new NativeApproval("mod/mine.mod", "nat.dll", Sha)], true));
        Assert.Empty(UnapprovedMods.On(diff, library, [], false));
    }
}
