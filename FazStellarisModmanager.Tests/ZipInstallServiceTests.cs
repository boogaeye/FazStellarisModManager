using FazStellarisModmanager.Core;
using FazStellarisModmanager.Core.Install;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Paths;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public sealed class ZipInstallServiceTests : IDisposable
{
    readonly FakeInstall _fake = new();
    readonly ModManagerService _manager;
    readonly ZipInstallService _install;
    int _afterInstall;

    public ZipInstallServiceTests()
    {
        var paths = new AppPaths(_fake.DataDir);
        SettingsStore.Save(paths.Settings, new AppSettings(UserDir: _fake.UserDir));
        _manager = new ModManagerService(paths, _ => _fake.GameDir) { IsLauncherRunning = () => false, DefaultUserDir = () => _fake.UserDir };
        _install = new ZipInstallService(_manager, folder => Directory.Delete(folder, true)) { AfterInstall = () => _afterInstall++ };
    }

    public void Dispose() => _fake.Dispose();

    string Zip(string name, params (string, string)[] entries) => TestZip.Create(Path.Combine(_fake.Root, "drops", name), entries);

    string NewMod(string zip, string mod, params (string, string)[] more) =>
        Zip(zip, [($"{mod}.mod", $"name=\"{mod.ToUpperInvariant()}\"\n"), ($"{mod}/common/{mod}.txt", mod), .. more]);

    string LocalAgain() => Zip("local.zip", ("local.mod", "name=\"Local Mod\"\n"), ("local/common/new.txt", "new"));

    bool Has(string relative) => File.Exists(Path.Combine(_fake.UserDir, "mod", relative));

    [Fact]
    public async Task A_new_mod_installs_at_once()
    {
        await _install.DropAsync([NewMod("x.zip", "x", ("README.txt", "r"), ("game/snl.dll", "d"))]);

        Assert.True(Has("x/common/x.txt"));
        Assert.Equal("local:x.mod", Assert.Single(_install.Installed).Key);
        Assert.Contains(_manager.Library, m => m.Key == "local:x.mod");
        Assert.Equal((1, 1, false), (_install.Version, _afterInstall, _install.IsError));
        Assert.Equal("Installed X. 2 other files in the zip were not installed.", _install.Message);
        Assert.Null(_install.Asking);
        Assert.False(_install.IsBusy);
    }

    [Fact]
    public async Task Installing_never_approves_code()
    {
        await _install.DropAsync([NewMod("nat.zip", "nat", ("nat/native/mod.json", """{"id":"nat","name":"Nat","dll":"nat.dll"}"""), ("nat/native/nat.dll", "code"))]);

        var list = new ModList("L", [new ModListEntry("local:nat.mod", "NAT", "mod/nat.mod", null)], []);
        Assert.Equal(NativeStatus.NeedsApproval, Assert.Single(_manager.CheckNative(list)).Status);
    }

    [Fact]
    public async Task Replacing_asks_first_and_writes_nothing_until_then()
    {
        await _install.DropAsync([LocalAgain(), NewMod("x.zip", "x")]);

        Assert.Equal([("Local Mod", InstallState.Replaces), ("X", InstallState.New)], _install.Asking!.Select(c => (c.Mod.Name, c.State)));
        Assert.False(Has("local/common/new.txt") || Has("x/common/x.txt"));
        Assert.Equal(0, _install.Version);

        await _install.InstallAsync(_install.Asking!);

        Assert.True(Has("local/common/new.txt") && Has("x/common/x.txt"));
        Assert.False(Has("local/common/y.txt"));
        Assert.Null(_install.Asking);
        Assert.Equal("Installed X. Replaced Local Mod.", _install.Message);
        Assert.Equal(1, _install.Version);
    }

    [Fact]
    public async Task Unticked_mods_are_not_installed_and_closing_installs_nothing()
    {
        var local = LocalAgain();
        await _install.DropAsync([local, NewMod("x.zip", "x")]);
        await _install.InstallAsync(_install.Asking!.Where(c => c.State == InstallState.New).ToList());
        Assert.True(Has("x/common/x.txt") && Has("local/common/y.txt"));

        await _install.DropAsync([local]);
        _install.Dismiss();

        Assert.Null(_install.Asking);
        Assert.Null(_install.Message);
        Assert.True(Has("local/common/y.txt"));
    }

    [Fact]
    public async Task A_copy_that_must_be_kept_is_explained_without_asking()
    {
        _fake.Write("user/mod/local/.git/HEAD", "ref");

        await _install.DropAsync([LocalAgain()]);

        Assert.Null(_install.Asking);
        Assert.StartsWith("Nothing was installed. Local Mod: your copy in ", _install.Message);
        Assert.Contains("git repository", _install.Message);
        Assert.True(_install.IsError);
        Assert.Equal(0, _install.Version);
    }

    [Fact]
    public async Task Only_zips_are_taken()
    {
        await _install.DropAsync([_fake.Write("drops/a.rar", "x"), Path.Combine(_fake.UserDir, "mod")]);

        Assert.Equal(("Only .zip files can be installed.", true), (_install.Message, _install.IsError));
    }

    [Fact]
    public async Task A_bad_zip_does_not_stop_the_good_ones()
    {
        await _install.DropAsync([_fake.Write("drops/bad.zip", "no zip"), Zip("empty.zip", ("a.txt", "a")), NewMod("x.zip", "x")]);

        Assert.True(Has("x/common/x.txt"));
        Assert.Equal("Installed X. bad.zip: This is not a zip file, or it is damaged. empty.zip: No mod was found in this zip.", _install.Message);
        Assert.True(_install.IsError);
    }

    [Fact]
    public async Task The_same_mod_in_two_zips_is_installed_once()
    {
        await _install.DropAsync([NewMod("one.zip", "x"), NewMod("two.zip", "x")]);

        Assert.Equal("Installed X. X from two.zip: it is in one.zip too.", _install.Message);
    }

    [Fact]
    public async Task A_drop_while_asking_changes_nothing()
    {
        await _install.DropAsync([LocalAgain()]);
        var asking = _install.Asking;

        await _install.DropAsync([NewMod("x.zip", "x")]);

        Assert.Same(asking, _install.Asking);
        Assert.False(Has("x.mod"));
        Assert.Equal("Finish the current install first.", _install.Message);
    }

    [Fact]
    public async Task A_refused_write_names_the_folder_and_the_reason()
    {
        var descriptor = Path.Combine(_fake.UserDir, "mod", "local.mod");
        await _install.DropAsync([LocalAgain()]);
        File.SetAttributes(descriptor, FileAttributes.ReadOnly);
        try { await _install.InstallAsync(_install.Asking!); }
        finally { File.SetAttributes(descriptor, FileAttributes.Normal); }

        Assert.StartsWith($"Nothing was installed. Local Mod could not be written to {Path.Combine(_fake.UserDir, "mod")}: ", _install.Message);
        Assert.True(_install.IsError);
        Assert.True(Has("local/common/y.txt"));
    }

    [Fact]
    public async Task Installed_mods_can_be_added_to_the_list()
    {
        var list = new EditedModList();
        await _install.DropAsync([NewMod("x.zip", "x")]);
        Assert.False(_install.CanAddTo(list)); // no list loaded yet
        list.Set(new ModList("L", [], []));
        Assert.True(_install.CanAddTo(list));

        _install.AddTo(list);

        Assert.Equal(["mod/x.mod"], list.Mods.Select(m => m.DescriptorRel));
        Assert.False(_install.CanAddTo(list));
        Assert.Equal(1, _install.ListVersion);
        Assert.Equal("Added X to your list. Click Apply on the Mods tab to use it.", _install.Message);
    }
}
