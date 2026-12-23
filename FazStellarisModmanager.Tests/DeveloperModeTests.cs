using FazStellarisModmanager.Core;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Paths;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class DeveloperModeTests
{
    const string Game = "lib/steamapps/common/Stellaris/";

    static string Config(string gameDir) => Path.Combine(gameDir, "snl.cfg");

    static ModManagerService Create(FakeInstall fake, bool loader = true)
    {
        if (loader)
            foreach (var dll in new[] { "version.dll", "snl.dll" }) fake.Write(Game + dll, "x");
        var paths = new AppPaths(fake.DataDir);
        SettingsStore.Save(paths.Settings, new AppSettings(UserDir: fake.UserDir));
        return new ModManagerService(paths, dir => dir ?? fake.GameDir) { IsLauncherRunning = () => false, DefaultUserDir = () => fake.UserDir };
    }

    static ModList AddNative(FakeInstall fake, string code)
    {
        fake.Write("user/mod/nat.mod", "name=\"Nat\"\npath=\"mod/nat\"\n");
        fake.Write("user/mod/nat/native/mod.json", """{"id":"nat","name":"Nat","dll":"nat.dll"}""");
        fake.Write("user/mod/nat/native/nat.dll", code);
        return new ModList("L", [new ModListEntry("local:nat.mod", "Nat", "mod/nat.mod", null)], []);
    }

    // ---- snl.cfg ----

    [Theory]
    [InlineData("approve_all = 1", true)]
    [InlineData("  approve_all=1", true)]
    [InlineData("managed = 0\r\napprove_all = 1", true)]
    [InlineData(LoaderConfig.Line, true)]
    [InlineData("", false)]
    [InlineData("approve_all = 0\napprove_all = 1", false)] // the loader stops at the first one
    [InlineData("approve_all = 0.0", false)]
    [InlineData("approve_all = yes\napprove_all = 1", true)] // not a number: the loader reads on
    [InlineData("# approve_all = 1", false)]
    [InlineData("xapprove_all = 1", false)]
    public void Reads_the_setting_as_the_loader_does(string text, bool on) => Assert.Equal(on, LoaderConfig.ApprovesAll(text));

    [Theory]
    [InlineData(null)]
    [InlineData("managed = 0")]
    [InlineData("approve_all = 0\r\nmanaged = 0\r\n")]
    [InlineData("\u00EF\u00BB\u00BFmanaged = 0\n\u00E9\u0001")] // a BOM and bytes that are not UTF-8, as Latin-1
    public void Turning_the_check_off_and_back_leaves_the_file_as_it_was(string? before)
    {
        using var dir = new TempDir();
        if (before is not null) File.WriteAllText(Config(dir.Path), before, System.Text.Encoding.Latin1);

        LoaderConfig.TurnCheckOff(dir.Path);
        Assert.True(LoaderConfig.ApprovesAll(File.ReadAllText(Config(dir.Path), System.Text.Encoding.Latin1)));
        LoaderConfig.Restore(dir.Path);

        Assert.Equal(before is not null, File.Exists(Config(dir.Path)));
        if (before is not null) Assert.Equal(System.Text.Encoding.Latin1.GetBytes(before), File.ReadAllBytes(Config(dir.Path)));
    }

    [Fact]
    public void The_users_own_approve_all_is_left_alone()
    {
        using var dir = new TempDir();
        dir.Write("snl.cfg", "approve_all = 1");

        LoaderConfig.TurnCheckOff(dir.Path);
        Assert.Equal("approve_all = 1", File.ReadAllText(Config(dir.Path)));
        LoaderConfig.Restore(dir.Path);

        Assert.Equal("approve_all = 1", File.ReadAllText(Config(dir.Path)));
    }

    // ---- the mode ----

    [Fact]
    public void On_turns_the_games_check_off_and_off_turns_it_back_on()
    {
        using var fake = new FakeInstall();
        var mode = new DeveloperMode(Create(fake));
        var changes = 0;
        mode.Changed += () => changes++;

        mode.TurnOn();
        mode.TurnOn();
        Assert.True(mode.IsOn);
        Assert.Null(mode.GameStillChecks);
        Assert.Equal(LoaderConfig.Line, File.ReadAllText(Config(fake.GameDir)).TrimEnd());

        mode.TurnOff();
        Assert.False(mode.IsOn);
        Assert.False(File.Exists(Config(fake.GameDir)));
        Assert.True(changes >= 2);
    }

    [Fact]
    public void Without_the_loader_nothing_is_written_and_the_reason_is_given()
    {
        using var fake = new FakeInstall();
        var mode = new DeveloperMode(Create(fake, loader: false));

        mode.TurnOn();

        Assert.True(mode.IsOn);
        Assert.Contains("loader is not installed", mode.GameStillChecks);
        Assert.False(File.Exists(Config(fake.GameDir)));
    }

    [Fact]
    public void A_config_that_cannot_be_written_still_switches_the_mode_on()
    {
        using var fake = new FakeInstall();
        var mode = new DeveloperMode(Create(fake));
        fake.Write(Game + "snl.cfg", "managed = 0");
        File.SetAttributes(Config(fake.GameDir), FileAttributes.ReadOnly);
        try
        {
            mode.TurnOn();

            Assert.True(mode.IsOn);
            Assert.NotNull(mode.GameStillChecks);
            Assert.Equal("managed = 0", File.ReadAllText(Config(fake.GameDir)));
        }
        finally { File.SetAttributes(Config(fake.GameDir), FileAttributes.Normal); }
    }

    [Fact]
    public void A_check_that_cannot_be_turned_back_on_is_reported()
    {
        using var fake = new FakeInstall();
        var mode = new DeveloperMode(Create(fake));
        mode.TurnOn();
        File.SetAttributes(Config(fake.GameDir), FileAttributes.ReadOnly);
        try
        {
            mode.TurnOff();

            Assert.False(mode.IsOn);
            Assert.Contains("snl.cfg", mode.GameStillUnchecked);
        }
        finally { File.SetAttributes(Config(fake.GameDir), FileAttributes.Normal); }

        mode.CleanUp();
        Assert.Null(mode.GameStillUnchecked);
        Assert.False(File.Exists(Config(fake.GameDir)));
    }

    [Fact]
    public void Clean_up_removes_the_line_a_crash_left_behind()
    {
        using var fake = new FakeInstall();
        var manager = Create(fake);
        fake.Write(Game + "snl.cfg", "managed = 0");
        new DeveloperMode(manager).TurnOn(); // never turned off

        new DeveloperMode(manager).CleanUp();

        Assert.Equal("managed = 0", File.ReadAllText(Config(fake.GameDir)));
    }

    [Fact]
    public void Turning_on_again_follows_a_changed_game_folder()
    {
        using var fake = new FakeInstall();
        var manager = Create(fake);
        var other = Path.Combine(fake.Root, "other");
        foreach (var dll in new[] { "version.dll", "snl.dll" }) fake.Write("other/" + dll, "x");
        var mode = new DeveloperMode(manager);
        mode.TurnOn();

        manager.UpdateSettings(manager.Settings with { GameDir = other });
        mode.TurnOn();

        Assert.False(File.Exists(Config(fake.GameDir)));
        Assert.True(File.Exists(Config(other)));
    }

    // ---- approving ----

    [Fact]
    public void Off_asks_about_new_code_and_approves_nothing()
    {
        using var fake = new FakeInstall();
        var manager = Create(fake);
        var list = AddNative(fake, "code");

        Assert.Equal("Nat", Assert.Single(new DeveloperMode(manager).ToAsk(list)).Entry.Name);

        Assert.False(File.Exists(NativeApprovals.FileIn(fake.UserDir)));
    }

    [Fact]
    public void On_approves_new_and_rebuilt_code_without_asking()
    {
        using var fake = new FakeInstall();
        var manager = Create(fake);
        var mode = new DeveloperMode(manager);
        mode.TurnOn();

        foreach (var build in new[] { "first", "second" })
        {
            var list = AddNative(fake, build);
            Assert.Empty(mode.ToAsk(list));
            Assert.Equal(NativeStatus.Ok, Assert.Single(manager.CheckNative(list)).Status);
        }
        mode.TurnOff();
        Assert.Empty(mode.ToAsk(AddNative(fake, "second"))); // what was applied stays approved
    }
}
