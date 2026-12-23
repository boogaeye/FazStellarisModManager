using FazStellarisModmanager.Core.Install;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public sealed class ZipInstallerTests : IDisposable
{
    readonly FakeInstall _fake = new();
    readonly List<string> _recycled = [];

    public void Dispose() => _fake.Dispose();

    string Mod(string relative) => Path.Combine(_fake.UserDir, "mod", relative.Replace('/', Path.DirectorySeparatorChar));

    (string Zip, ZipMod Mod) Zip(params (string, string)[] entries)
    {
        var path = TestZip.Create(Path.Combine(_fake.Root, "drops", Guid.NewGuid().ToString("N") + ".zip"), entries);
        return (path, Assert.Single(ModZip.Read(path).Mods));
    }

    // Stands in for the Recycle Bin: notes the folder's name and files, then deletes it.
    void Recycle(string folder)
    {
        _recycled.Add(Path.GetFileName(folder) + ": " + string.Join(", ", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal)));
        Directory.Delete(folder, true);
    }

    string? Install((string Zip, ZipMod Mod) z) => ZipInstaller.Install(z.Zip, z.Mod, _fake.UserDir, Recycle);

    void AssertNothingLeftBehind() => Assert.Empty(Directory.EnumerateDirectories(Path.Combine(_fake.UserDir, "mod"), ".faz_install_*"));

    [Fact]
    public void A_new_mod_is_unpacked_and_found_by_the_library()
    {
        var z = Zip(
            ("wrap/x.mod", "name=\"X Mod\"\npath=\"C:/Users/friend/Stellaris/mod/x\"\narchive=\"mod/old.zip\"\nreplace_path=\"common/traits\"\nremote_file_id=\"42\"\n"),
            ("wrap/x/common/a.txt", "a"), ("wrap/x/gfx/deep/b.txt", "b"), ("wrap/x/.git/HEAD", "h"), ("wrap/README.txt", "r"));
        Assert.Equal(new InstallPlan(InstallState.New, z.Mod), ZipInstaller.PlanFor(z.Mod, _fake.UserDir));

        Assert.Null(Install(z));

        Assert.Equal("a", File.ReadAllText(Mod("x/common/a.txt")));
        Assert.Equal("b", File.ReadAllText(Mod("x/gfx/deep/b.txt")));
        Assert.False(Directory.Exists(Mod("x/.git")));
        Assert.False(File.Exists(Mod("README.txt")));
        Assert.Equal("name=\"X Mod\"\nreplace_path=\"common/traits\"\nremote_file_id=\"42\"\npath=\"mod/x\"\n",
            File.ReadAllText(Mod("x.mod")).Replace("\r", "").Replace("\n\n", "\n").Replace("\n\n", "\n"));
        var mod = ModLibrary.Scan(_fake.UserDir).Single(m => m.Key == "local:x.mod");
        Assert.Equal(("X Mod", Mod("x")), (mod.Name, mod.ContentPath));
        Assert.Empty(_recycled);
        AssertNothingLeftBehind();
    }

    [Fact]
    public void Replacing_leaves_only_the_new_files_and_recycles_the_old_folder()
    {
        var z = Zip(("local.mod", "name=\"Local Mod\"\n"), ("local/common/new.txt", "new"));
        Assert.Equal(InstallState.Replaces, ZipInstaller.PlanFor(z.Mod, _fake.UserDir).State);

        Assert.Null(Install(z));

        Assert.Equal(["new.txt"], Directory.EnumerateFiles(Mod("local"), "*", SearchOption.AllDirectories).Select(Path.GetFileName));
        Assert.Equal(["local: common/y.txt"], _recycled);
        AssertNothingLeftBehind();
    }

    [Theory]
    [InlineData("user/mod/local/.git/HEAD")]
    [InlineData("user/mod/local/.git")] // a worktree or submodule
    [InlineData("user/mod/local/parts/one/.git/HEAD")]
    public void A_folder_with_a_repository_is_never_replaced(string gitFile)
    {
        _fake.Write(gitFile, "ref");
        AssertKept(Zip(("local.mod", "name=\"Local Mod\"\n"), ("local/common/new.txt", "new")), "git");
    }

    [Fact]
    public void A_mod_kept_outside_the_mod_folder_is_never_replaced()
    {
        _fake.Write("source/local/common/y.txt", "mine");
        _fake.Write("user/mod/local.mod", $"name=\"Local Mod\"\npath=\"{Path.Combine(_fake.Root, "source", "local").Replace('\\', '/')}\"\n");
        AssertKept(Zip(("local.mod", "name=\"Local Mod\"\n"), ("local/common/new.txt", "new")), "outside");
    }

    void AssertKept((string Zip, ZipMod Mod) z, string reason)
    {
        var descriptor = File.ReadAllText(Mod("local.mod"));
        var (state, _, why, _) = ZipInstaller.PlanFor(z.Mod, _fake.UserDir);
        Assert.Equal(InstallState.Kept, state);
        Assert.Contains(reason, why);

        Assert.Throws<InvalidOperationException>(() => Install(z));

        Assert.Equal(descriptor, File.ReadAllText(Mod("local.mod")));
        Assert.Equal("local y", File.ReadAllText(Mod("local/common/y.txt")));
        Assert.False(File.Exists(Mod("local/common/new.txt")));
        AssertNothingLeftBehind();
    }

    [Fact]
    public void A_descriptor_that_points_nowhere_is_replaced()
    {
        _fake.Write("user/mod/x.mod", "name=\"X\"\npath=\"C:/Users/friend/no/such/mod/x\"\n");
        var z = Zip(("x.mod", "name=\"X\"\n"), ("x/a.txt", "a"));

        Assert.Equal(new InstallPlan(InstallState.Replaces, z.Mod, Replaces: "X"), ZipInstaller.PlanFor(z.Mod, _fake.UserDir));
        Install(z);

        Assert.Equal(Mod("x"), ModLibrary.Scan(_fake.UserDir).Single(m => m.Key == "local:x.mod").ContentPath);
    }

    [Fact]
    public void A_folder_that_is_a_link_is_never_replaced()
    {
        _fake.Write("source/x/a.txt", "mine");
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                   $"/c mklink /J \"{Mod("x")}\" \"{Path.Combine(_fake.Root, "source", "x")}\"") { CreateNoWindow = true })!) p.WaitForExit();
        var z = Zip(("x.mod", "name=\"X\"\n"), ("x/a.txt", "new"));

        Assert.Equal(InstallState.Kept, ZipInstaller.PlanFor(z.Mod, _fake.UserDir).State);

        Assert.Throws<InvalidOperationException>(() => Install(z));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_fake.Root, "source", "x", "a.txt")));
    }

    [Fact]
    public void A_path_that_shares_its_line_is_replaced_and_the_next_line_stays_a_line()
    {
        Install(Zip(("x.mod", "name=\"X\" path=\"D:/mod/x\"\nremote_file_id=\"42\""), ("x/a.txt", "a")));

        // The loader only reads settings at the start of a line.
        Assert.Equal(["name=\"X\"", "remote_file_id=\"42\"", "path=\"mod/x\""], File.ReadAllLines(Mod("x.mod")).Select(l => l.Trim()));
    }

    [Fact]
    public void A_file_in_use_leaves_the_old_mod_working()
    {
        var descriptor = File.ReadAllText(Mod("local.mod"));
        var z = Zip(("local.mod", "name=\"New\"\n"), ("local/common/new.txt", "new"));

        using (File.OpenRead(Mod("local/common/y.txt")))
            Assert.ThrowsAny<IOException>(() => Install(z));

        Assert.Equal("local y", File.ReadAllText(Mod("local/common/y.txt")));
        Assert.False(File.Exists(Mod("local/common/new.txt")));
        Assert.Equal(descriptor, File.ReadAllText(Mod("local.mod")));
        Assert.Empty(_recycled);
        AssertNothingLeftBehind();
    }

    [Fact]
    public void A_descriptor_that_cannot_be_written_puts_the_old_folder_back()
    {
        var descriptor = File.ReadAllText(Mod("local.mod"));
        var z = Zip(("local.mod", "name=\"New\"\n"), ("local/common/new.txt", "new"));

        using (new FileStream(Mod("local.mod"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(() => Install(z));

        Assert.Equal("local y", File.ReadAllText(Mod("local/common/y.txt")));
        Assert.False(File.Exists(Mod("local/common/new.txt")));
        Assert.Equal(descriptor, File.ReadAllText(Mod("local.mod")));
        Assert.Empty(_recycled);
        AssertNothingLeftBehind();
    }

    [Fact]
    public void When_the_recycle_bin_refuses_the_mod_is_installed_and_the_old_copy_is_named()
    {
        var z = Zip(("local.mod", "name=\"Local Mod\"\n"), ("local/common/new.txt", "new"));

        var note = ZipInstaller.Install(z.Zip, z.Mod, _fake.UserDir, _ => throw new IOException("the bin is full"));

        Assert.Equal("new", File.ReadAllText(Mod("local/common/new.txt")));
        Assert.Contains("the bin is full", note);
        var old = Path.Combine(Assert.Single(Directory.EnumerateDirectories(Mod(""), ".faz_install_*")), "old", "local");
        Assert.Contains(old, note);
        Assert.Equal("local y", File.ReadAllText(Path.Combine(old, "common", "y.txt")));
    }

    [Fact]
    public void A_descriptor_at_the_top_installs_the_whole_zip()
    {
        var path = TestZip.Create(Path.Combine(_fake.Root, "drops", "My Mod.zip"), ("descriptor.mod", "name=\"Mine\"\n"), ("common/a.txt", "a"));

        ZipInstaller.Install(path, Assert.Single(ModZip.Read(path).Mods), _fake.UserDir, Recycle);

        Assert.Equal("a", File.ReadAllText(Mod("My Mod/common/a.txt")));
        Assert.Equal(Mod("My Mod"), ModLibrary.Scan(_fake.UserDir).Single(m => m.Name == "Mine").ContentPath);
    }

    [Fact]
    public void A_folder_that_belongs_to_another_mod_is_never_replaced() =>
        AssertKept(Zip(("x.mod", "name=\"X\"\npath=\"mod/local\"\n"), ("local/common/new.txt", "new")), "belongs to your mod \"Local Mod\"");

    [Fact]
    public void An_installed_mod_keeps_its_own_folder_name()
    {
        var z = Zip(("local.mod", "name=\"Better Mod\"\npath=\"mod/other\"\n"), ("other/common/new.txt", "new"));
        var plan = ZipInstaller.PlanFor(z.Mod, _fake.UserDir);
        Assert.Equal((InstallState.Replaces, "Local Mod", "local"), (plan.State, plan.Replaces, plan.Mod.Folder));

        Install(z);

        Assert.True(File.Exists(Mod("local/common/new.txt")));
        Assert.False(Directory.Exists(Mod("other")));
        Assert.Equal(["local: common/y.txt"], _recycled);
        Assert.Equal(Mod("local"), ModLibrary.Scan(_fake.UserDir).Single(m => m.Name == "Better Mod").ContentPath);
    }

    [Fact]
    public void A_mod_you_have_under_another_file_name_is_replaced_where_it_is()
    {
        // As downloaded from GitHub: the folder is named after the branch.
        var z = Zip(("local-main/descriptor.mod", "name=\"local mod \"\n"), ("local-main/common/new.txt", "new"));
        var plan = ZipInstaller.PlanFor(z.Mod, _fake.UserDir);
        Assert.Equal((InstallState.Replaces, "Local Mod", "local", "local"), (plan.State, plan.Replaces, plan.Mod.File, plan.Mod.Folder));

        Install(z);

        Assert.True(File.Exists(Mod("local/common/new.txt")));
        Assert.False(File.Exists(Mod("local-main.mod")) || Directory.Exists(Mod("local-main")));
        Assert.Empty(DupeConflicts.Find(ModLibrary.Scan(_fake.UserDir)));
    }

    [Fact]
    public void A_mod_you_develop_under_another_file_name_is_kept()
    {
        _fake.Write("source/local/common/y.txt", "mine");
        _fake.Write("user/mod/local.mod", $"name=\"Local Mod\"\npath=\"{Path.Combine(_fake.Root, "source", "local").Replace('\\', '/')}\"\n");
        var z = Zip(("local-main/descriptor.mod", "name=\"Local Mod\"\n"), ("local-main/common/new.txt", "new"));

        Assert.Equal(InstallState.Kept, ZipInstaller.PlanFor(z.Mod, _fake.UserDir).State);
        Assert.Throws<InvalidOperationException>(() => Install(z));
        Assert.False(File.Exists(Mod("local-main.mod")));
    }

    [Fact]
    public void A_mod_you_have_from_the_Workshop_is_new_with_a_warning()
    {
        _fake.Write("user/mod/ugc_111.mod", $"name=\"Workshop One\"\npath=\"{_fake.WorkshopDir.Replace('\\', '/')}/111\"\nremote_file_id=\"111\"\n");
        var z = Zip(("one.mod", "name=\"Workshop One\"\n"), ("one/common/x.txt", "x"));

        var plan = ZipInstaller.PlanFor(z.Mod, _fake.UserDir);

        Assert.Equal((InstallState.New, null, "one"), (plan.State, plan.Replaces, plan.Mod.File));
        Assert.Contains("from the Workshop too", plan.Reason);
    }

    [Theory]
    [InlineData("name=\"Faz Addons\"\n")]
    [InlineData("name=\"X\"\npath=\"mod/faz_addons\"\n")]
    public void The_managers_own_addon_mod_is_never_replaced(string descriptor)
    {
        _fake.Write("user/mod/faz_addons.mod", "name=\"Faz Addons\"\npath=\"mod/faz_addons\"\n");
        _fake.Write("user/mod/faz_addons/common/a.txt", "built");
        var z = Zip(("x.mod", descriptor), ((descriptor.Contains("path") ? "faz_addons" : "x") + "/common/a.txt", "other"));

        Assert.Equal(InstallState.Kept, ZipInstaller.PlanFor(z.Mod, _fake.UserDir).State);
        Assert.Throws<InvalidOperationException>(() => Install(z));
        Assert.Equal("built", File.ReadAllText(Mod("faz_addons/common/a.txt")));
    }

    // What an install leaves when the manager is closed in the middle: "new" is still there, and the old folder is out of its place.
    string Interrupted(bool oldMoved)
    {
        var staging = Mod(".faz_install_0123");
        _fake.Write("user/mod/.faz_install_0123/new/common/half.txt", "half");
        if (oldMoved)
        {
            Directory.CreateDirectory(Path.Combine(staging, "old"));
            Directory.Move(Mod("local"), Path.Combine(staging, "old", "local"));
        }
        return staging;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_interrupted_install_is_undone_at_the_next_start(bool oldMoved)
    {
        var staging = Interrupted(oldMoved);

        ZipInstaller.CleanUp(_fake.UserDir);

        Assert.Equal("local y", File.ReadAllText(Mod("local/common/y.txt")));
        Assert.False(Directory.Exists(staging));
    }

    [Fact]
    public void An_old_copy_the_recycle_bin_refused_stays_where_the_message_said()
    {
        var old = _fake.Write("user/mod/.faz_install_0123/old/gone/a.txt", "a");

        ZipInstaller.CleanUp(_fake.UserDir);

        Assert.True(File.Exists(old));
        Assert.False(Directory.Exists(Mod("gone")));
    }

    [Fact]
    public void An_install_running_in_another_manager_is_left_alone()
    {
        var z = Zip(("local.mod", "name=\"Local Mod\"\n"), ("local/common/new.txt", "new"));
        var stillThere = false;

        ZipInstaller.Install(z.Zip, z.Mod, _fake.UserDir, old =>
        {
            var fresh = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(old)!)!, "new");
            Directory.CreateDirectory(fresh);
            ZipInstaller.CleanUp(_fake.UserDir);
            stillThere = Directory.Exists(fresh);
            Directory.Delete(old, true);
        });

        Assert.True(stillThere);
        AssertNothingLeftBehind();
    }
}
