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

    static readonly (string, string)[] Code = [("nat/native/mod.json", """{"id":"nat","name":"Nat","dll":"nat.dll"}"""), ("nat/native/nat.dll", "code")];

    [Fact]
    public async Task A_mod_with_code_says_it_still_has_to_be_approved()
    {
        await _install.DropAsync([NewMod("nat.zip", "nat", Code)]);

        Assert.Equal("Installed NAT. NAT runs code that isn't approved yet: Apply on the Mods tab asks you about it.", _install.Message);
    }

    [Fact]
    public async Task In_developer_mode_it_says_that_nobody_will_ask()
    {
        var install = new ZipInstallService(_manager, _ => { }) { ApprovesCode = () => true };
        var list = new EditedModList();
        list.Set(new ModList("L", [], []));

        await install.DropAsync([NewMod("nat.zip", "nat", Code)]);
        Assert.Equal("Installed NAT. NAT runs code. Developer mode is on, so Apply approves it without asking.", install.Message);

        install.AddTo(list);
        Assert.EndsWith("NAT runs code. Developer mode is on, so Apply approves it without asking.", install.Message);
    }

    [Fact]
    public async Task A_refused_zip_installs_none_of_its_mods()
    {
        await _install.DropAsync([NewMod("both.zip", "a", ("nul.mod", "name=\"N\"\n"), ("nul/a.txt", "n")), NewMod("x.zip", "x")]);

        Assert.False(Has("a.mod"));
        Assert.StartsWith("Installed X. both.zip: This zip was refused", _install.Message);
    }

    [Fact]
    public async Task A_mod_you_have_from_the_Workshop_asks_first_and_warns_after()
    {
        _fake.Write("user/mod/ugc_111.mod", $"name=\"Workshop One\"\npath=\"{_fake.WorkshopDir.Replace('\\', '/')}/111\"\nremote_file_id=\"111\"\n");
        await _install.DropAsync([Zip("one.zip", ("one.mod", "name=\"Workshop One\"\n"), ("one/common/x.txt", "x"))]);
        Assert.Contains("from the Workshop too", Assert.Single(_install.Asking!).Reason);

        await _install.InstallAsync(_install.Asking!);

        Assert.True(_install.IsError);
        Assert.Equal("Installed Workshop One. You now have more than one mod named \"Workshop One\", and Stellaris loads none of them: click Apply on the Mods tab to choose one.", _install.Message);
    }

    [Fact]
    public async Task The_question_names_the_mod_that_would_go()
    {
        await _install.DropAsync([Zip("z.zip", ("local.mod", "name=\"Other\"\n"), ("local/a.txt", "a"))]);

        Assert.Equal("Local Mod", Assert.Single(_install.Asking!).Replaces);
    }

    [Fact]
    public async Task Two_mods_with_one_name_are_not_both_installed()
    {
        await _install.DropAsync([Zip("one.zip", ("a.mod", "name=\"Same\"\n"), ("a/a.txt", "a")), Zip("two.zip", ("b.mod", "name=\"same\"\n"), ("b/a.txt", "a"))]);

        Assert.Equal("Installed Same. same from two.zip: it is in one.zip too.", _install.Message);
    }

    [Fact]
    public async Task Many_skipped_mods_are_not_all_named()
    {
        await _install.DropAsync([NewMod("x.zip", "x", [.. Enumerable.Range(1, 9).Select(i => ($"ugc_{i}.mod", $"name=\"W{i}\"\npath=\"C:/steam/{i}\"\n"))])]);

        Assert.StartsWith("Installed X. Not installed: W1 (a Workshop mod: get it from Steam), ", _install.Message);
        Assert.EndsWith(" and 3 more.", _install.Message);
    }
}
