using FazStellarisModmanager.Core;
using FazStellarisModmanager.Core.Game;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class NativeModTests
{
    const string Manifest = """{"id":"my_mod","name":"My Mod","version":"1.0.0","dll":"my_mod.dll","load_after":["Local Mod"]}""";

    // A local mod "mod/<name>.mod" with a native folder holding mod.json and a dll of the given bytes. Without a manifest of its own
    // the mod's id is its name.
    static void AddNative(FakeInstall fake, string name, string? manifest = null, string? dllBytes = "code", string dll = "my_mod.dll", bool content = false)
    {
        manifest ??= Manifest.Replace("\"id\":\"my_mod\"", $"\"id\":\"{name}\"");
        fake.Write($"user/mod/{name}.mod", $"name=\"{name}\"\npath=\"mod/{name}\"\n");
        fake.Write($"user/mod/{name}/native/mod.json", manifest);
        if (dllBytes is not null) fake.Write($"user/mod/{name}/native/{dll}", dllBytes);
        if (content) fake.Write($"user/mod/{name}/events/e.txt", "x");
    }

    static ModManagerService Create(FakeInstall fake)
    {
        var paths = new AppPaths(fake.DataDir);
        SettingsStore.Save(paths.Settings, new AppSettings(UserDir: fake.UserDir));
        return new ModManagerService(paths, _ => fake.GameDir) { IsLauncherRunning = () => false, DefaultUserDir = () => fake.UserDir };
    }

    static ModList ListOf(params string[] names) =>
        new("L", names.Select(n => new ModListEntry($"local:{n}.mod", n, $"mod/{n}.mod", null)).ToList(), []);

    // ---- manifest ----

    [Fact]
    public void Assembly_is_accepted_in_place_of_dll()
    {
        var m = NativeManifest.Parse("""{"id":"cs","name":"Cs","assembly":"Cs.dll"}""");
        Assert.True(m.IsManaged);
        Assert.Equal("Cs.dll", m.CodeFile);
        Assert.Null(m.Dll);
    }

    [Fact]
    public void Dll_and_assembly_together_are_refused() =>
        Assert.Equal("mod.json must have \"dll\" or \"assembly\", not both",
            Assert.Throws<InvalidDataException>(() => NativeManifest.Parse("""{"id":"a","name":"A","dll":"a.dll","assembly":"b.dll"}""")).Message);

    [Fact]
    public void Neither_is_refused() =>
        Assert.Equal("mod.json has no \"dll\" or \"assembly\"",
            Assert.Throws<InvalidDataException>(() => NativeManifest.Parse("""{"id":"a","name":"A"}""")).Message);

    [Theory]
    [InlineData("""{"id":"a","name":"N","assembly":"..\x.dll"}""")]
    [InlineData("""{"id":"a","name":"N","assembly":"x.exe"}""")]
    [InlineData("""{"id":"a","name":"N","assembly":""}""")]
    public void Assembly_follows_the_same_file_name_rule_as_dll(string json) =>
        Assert.Throws<InvalidDataException>(() => NativeManifest.Parse(json));

    [Fact]
    public void Info_of_an_assembly_mod_hashes_the_assembly()
    {
        var dir = Path.Combine(Path.GetTempPath(), "snl-asm-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "native"));
            File.WriteAllText(Path.Combine(dir, "native", "mod.json"), """{"id":"cs","name":"Cs","assembly":"Cs.dll"}""");
            var file = Path.Combine(dir, "native", "Cs.dll");
            File.WriteAllText(file, "managed");
            var info = NativeInfo.Read(dir)!;
            Assert.True(info.IsUsable);
            Assert.Equal(NativeApprovals.Sha256Of(file), info.Sha256);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Manifest_reads_all_fields()
    {
        var m = NativeManifest.Parse("""{"id":"a_1","name":"N","dll":"x.dll","version":"2","author":"me","description":"d","load_after":["A"],"load_before":["B","C"]}""");

        Assert.Equal(("a_1", "N", "x.dll", "2", "me", "d"), (m.Id, m.Name, m.Dll, m.Version, m.Author, m.Description));
        Assert.Equal(new[] { "A" }, m.LoadAfter);
        Assert.Equal(new[] { "B", "C" }, m.LoadBefore);
    }

    [Theory]
    [InlineData("""not json""")]
    [InlineData("""[1]""")]
    [InlineData("""{"name":"N","dll":"x.dll"}""")]                          // no id
    [InlineData("""{"id":"A","name":"N","dll":"x.dll"}""")]                 // upper case id
    [InlineData("""{"id":"a","name":"","dll":"x.dll"}""")]                  // empty name
    [InlineData("""{"id":"a","name":"N","dll":"..\\x.dll"}""")]             // leaves the native folder
    [InlineData("""{"id":"a","name":"N","dll":"sub/x.dll"}""")]
    [InlineData("""{"id":"a","name":"N","dll":"x.exe"}""")]
    [InlineData("""{"id":"a","name":"N","dll":"x .dll"}""")]
    [InlineData("""{"id":"a","name":"N","dll":".dll"}""")]
    [InlineData("""{"id":"a","name":"N","dll":"x.dll","version":3}""")]     // optional field of the wrong kind
    [InlineData("""{"id":"a","name":"N","dll":"x.dll","load_after":"A"}""")]
    public void Manifest_refuses_what_the_loader_refuses(string json) =>
        Assert.Throws<InvalidDataException>(() => NativeManifest.Parse(json));

    [Fact]
    public void Manifest_accepts_an_upper_case_dll_ending() =>
        Assert.Equal("X.DLL", NativeManifest.Parse("""{"id":"a","name":"N","dll":"X.DLL"}""").Dll);

    // ---- info and library ----

    [Fact]
    public void Scan_marks_native_mods_with_hash_and_content()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "code_only");
        AddNative(fake, "with_script", content: true);
        AddNative(fake, "broken", manifest: "{");
        AddNative(fake, "no_dll", dllBytes: null);

        var lib = ModLibrary.Scan(fake.UserDir).ToDictionary(m => m.Name);

        Assert.Null(lib["Local Mod"].Native);
        var code = lib["code_only"].Native!;
        Assert.Equal("code_only", code.Manifest!.Id);
        Assert.Equal(NativeApprovals.Sha256Of(Path.Combine(fake.UserDir, "mod", "code_only", "native", "my_mod.dll")), code.Sha256);
        Assert.Equal(64, code.Sha256!.Length);
        Assert.Equal(code.Sha256.ToLowerInvariant(), code.Sha256);
        Assert.False(code.HasContent);
        Assert.True(lib["with_script"].Native!.HasContent);
        Assert.Null(lib["broken"].Native!.Manifest);
        Assert.NotNull(lib["broken"].Native!.Error);
        Assert.NotNull(lib["no_dll"].Native!.Manifest);
        Assert.Null(lib["no_dll"].Native!.Sha256);
        Assert.Contains("my_mod.dll", lib["no_dll"].Native!.Error);
    }

    // ---- approvals ----

    [Fact]
    public void Approvals_round_trip_in_the_loaders_format()
    {
        using var fake = new FakeInstall();
        var sha = new string('a', 64);

        NativeApprovals.Approve(fake.UserDir, [new NativeApproval("mod/x.mod", "x.dll", sha)]);

        Assert.Equal("{\"approved\":[{\"descriptor\":\"mod/x.mod\",\"dll\":\"x.dll\",\"sha256\":\"" + sha + "\"}]}",
            File.ReadAllText(Path.Combine(fake.UserDir, "snl", "approved.json")));
        var loaded = NativeApprovals.Load(fake.UserDir);
        Assert.True(NativeApprovals.Allows(loaded, "MOD\\X.mod", "X.DLL", sha));
        Assert.False(NativeApprovals.Allows(loaded, "mod/x.mod", "x.dll", new string('b', 64)));
        Assert.False(NativeApprovals.Allows(loaded, "mod/y.mod", "x.dll", sha));
        Assert.False(NativeApprovals.Allows(loaded, "mod/x.mod", "y.dll", sha));
    }

    [Fact]
    public void Approving_again_replaces_the_old_hash_and_keeps_other_mods()
    {
        using var fake = new FakeInstall();
        var (a, b, c) = (new string('a', 64), new string('b', 64), new string('c', 64));
        NativeApprovals.Approve(fake.UserDir, [new("mod/x.mod", "x.dll", a), new("mod/y.mod", "y.dll", b)]);

        NativeApprovals.Approve(fake.UserDir, [new("mod/X.mod", "x.dll", c)]);

        var loaded = NativeApprovals.Load(fake.UserDir);
        Assert.False(NativeApprovals.Allows(loaded, "mod/x.mod", "x.dll", a));
        Assert.True(NativeApprovals.Allows(loaded, "mod/x.mod", "x.dll", c));
        Assert.True(NativeApprovals.Allows(loaded, "mod/y.mod", "y.dll", b));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"approved":5}""")]
    [InlineData("""{"approved":[{"descriptor":"mod/x.mod","dll":"x.dll","sha256":"short"},7]}""")]
    public void A_corrupt_approvals_file_approves_nothing(string text)
    {
        using var fake = new FakeInstall();
        fake.Write("user/snl/approved.json", text);

        Assert.Empty(NativeApprovals.Load(fake.UserDir));
    }

    // ---- check ----

    [Fact]
    public void Check_tells_the_states_apart()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "approved");
        AddNative(fake, "fresh");
        AddNative(fake, "broken", manifest: "{");
        AddNative(fake, "no_dll", dllBytes: null);
        AddNative(fake, "ugc_5");
        fake.Write("user/mod/copy.mod", "name=\"copy\"\npath=\"mod/copy\"\nremote_file_id=\"77\"\n");
        fake.Write("user/mod/copy/native/mod.json", Manifest);
        fake.Write("user/mod/copy/native/my_mod.dll", "code");
        var sha = NativeApprovals.Sha256Of(Path.Combine(fake.UserDir, "mod", "approved", "native", "my_mod.dll"));
        NativeApprovals.Approve(fake.UserDir, [new("mod/approved.mod", "my_mod.dll", sha), new("mod/ugc_5.mod", "my_mod.dll", sha), new("mod/copy.mod", "my_mod.dll", sha)]);
        var list = ListOf("local", "approved", "fresh", "broken", "no_dll", "ugc_5", "copy", "gone");

        var states = NativeCheck.Check(list, fake.UserDir, userDirIsDefault: true).ToDictionary(s => s.Entry.Name, s => s.Status);

        Assert.Equal(NativeStatus.NotNative, states["local"]);
        Assert.Equal(NativeStatus.Ok, states["approved"]);
        Assert.Equal(NativeStatus.NeedsApproval, states["fresh"]);
        Assert.Equal(NativeStatus.Broken, states["broken"]);
        Assert.Equal(NativeStatus.Broken, states["no_dll"]);
        Assert.Equal(NativeStatus.Workshop, states["ugc_5"]);
        Assert.Equal(NativeStatus.Workshop, states["copy"]);
        Assert.Equal(NativeStatus.NotNative, states["gone"]);
    }

    [Fact]
    public void Check_with_another_user_folder_turns_native_mods_off()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "fresh");

        var status = NativeCheck.Check(ListOf("fresh"), fake.UserDir, userDirIsDefault: false).Single();

        Assert.Equal(NativeStatus.UserDirOverride, status.Status);
        Assert.NotNull(status.Reason);
    }

    // ---- apply ----

    [Fact]
    public void Apply_leaves_out_unapproved_native_mods_and_says_so()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "fresh");
        var svc = Create(fake); // library never scanned: Apply must still notice

        var result = svc.Apply(ListOf("local", "fresh"));

        Assert.Equal(new[] { "mod/local.mod" }, DlcLoadFile.Read(fake.UserDir).EnabledMods);
        Assert.Contains("fresh", result.NativeWarning);
        Assert.Contains("not approved", result.NativeWarning);
        Assert.Equal(result.NativeWarning, result.Warning);
        Assert.False(File.Exists(Path.Combine(fake.UserDir, "snl", "approved.json")));
    }

    [Fact]
    public void Approved_native_mods_are_enabled_until_their_dll_changes()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "fresh");
        fake.Write("lib/steamapps/common/Stellaris/version.dll", "x");
        fake.Write("lib/steamapps/common/Stellaris/snl.dll", "x");
        var svc = Create(fake);
        var pending = svc.CheckNative(ListOf("local", "fresh")).Where(s => s.Status == NativeStatus.NeedsApproval).ToList();
        Assert.Equal("fresh", Assert.Single(pending).Entry.Name);

        svc.ApproveNative(pending);
        var result = svc.Apply(ListOf("local", "fresh"));

        Assert.Equal(new[] { "mod/local.mod", "mod/fresh.mod" }, DlcLoadFile.Read(fake.UserDir).EnabledMods);
        Assert.Null(result.Warning);

        fake.Write("user/mod/fresh/native/my_mod.dll", "other code");
        result = svc.Apply(ListOf("local", "fresh"));

        Assert.Equal(new[] { "mod/local.mod" }, DlcLoadFile.Read(fake.UserDir).EnabledMods);
        Assert.Contains("fresh", result.NativeWarning);
    }

    [Fact]
    public void Apply_warns_when_the_loader_is_not_in_the_game_folder()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "fresh");
        var svc = Create(fake);
        svc.ApproveNative(svc.CheckNative(ListOf("fresh")));

        var result = svc.Apply(ListOf("fresh"));

        Assert.Equal(new[] { "mod/fresh.mod" }, DlcLoadFile.Read(fake.UserDir).EnabledMods);
        Assert.Contains("native loader", result.NativeWarning);
    }

    [Fact]
    public void Apply_leaves_out_workshop_mods_with_code_even_when_approved()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "ugc_5");
        var sha = NativeApprovals.Sha256Of(Path.Combine(fake.UserDir, "mod", "ugc_5", "native", "my_mod.dll"));
        NativeApprovals.Approve(fake.UserDir, [new("mod/ugc_5.mod", "my_mod.dll", sha)]);
        var svc = Create(fake);

        var result = svc.Apply(new ModList("L", [new("ugc:5", "ugc_5", "mod/ugc_5.mod", "5")], []));

        Assert.Empty(DlcLoadFile.Read(fake.UserDir).EnabledMods);
        Assert.Contains("Workshop", result.NativeWarning);
    }

    [Fact]
    public void ApproveNative_only_approves_mods_that_wait_for_it()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "ugc_5");
        AddNative(fake, "broken", manifest: "{");
        var svc = Create(fake);

        svc.ApproveNative(svc.CheckNative(ListOf("ugc_5", "broken", "local")));

        Assert.Empty(NativeApprovals.Load(fake.UserDir));
    }

    // ---- found by review: the manager must read things exactly as the loader does ----

    [Fact]
    public void Manifest_with_a_repeated_key_is_refused()
    {
        // The loader takes the first "dll", a JSON library the last: the user would approve one file and the loader load the other.
        var ex = Assert.Throws<InvalidDataException>(() => NativeManifest.Parse("""{"id":"a","name":"N","dll":"a.dll","dll":"b.dll"}"""));
        Assert.Contains("dll", ex.Message);
    }

    [Fact]
    public void A_second_mod_with_the_same_id_is_off_like_in_the_loader()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "one", Manifest);
        AddNative(fake, "two", Manifest);
        var svc = Create(fake);
        svc.ApproveNative(svc.CheckNative(ListOf("one")));
        svc.ApproveNative(svc.CheckNative(ListOf("two")));

        var states = svc.CheckNative(ListOf("one", "two", "one"));

        Assert.Equal(NativeStatus.Ok, states[0].Status);
        Assert.Equal(NativeStatus.Broken, states[1].Status);
        Assert.Contains("already uses the id", states[1].Reason);
        Assert.Equal(NativeStatus.Broken, states[2].Status);
        Assert.Contains("more than once", states[2].Reason);
    }

    [Theory]
    [InlineData("name=\"m\"\npath=\"mod/first\"\npath=\"mod/second\"\n", "first")]           // the first path line counts
    [InlineData("name=\"m\"\ntags={\n\tpath=\"mod/first\"\n}\npath=\"mod/second\"\n", "first")] // even inside a block
    [InlineData("name=\"m\"\n  path  =  \"mod/first\"\n", "first")]                            // spaces are fine
    [InlineData("name=\"m\"\nPATH=\"mod/first\"\n", null)]                                    // the loader does not know PATH
    [InlineData("name=\"m\"\npath=mod/first\n", null)]                                        // nor a value without quotes
    public void Check_finds_the_mod_folder_the_way_the_loader_does(string descriptor, string? folder)
    {
        using var fake = new FakeInstall();
        fake.Write("user/mod/m.mod", descriptor);
        foreach (var name in new[] { "first", "second" })
        {
            fake.Write($"user/mod/{name}/native/mod.json", Manifest);
            fake.Write($"user/mod/{name}/native/my_mod.dll", name);
        }

        var status = NativeCheck.Check(ListOf("m"), fake.UserDir, userDirIsDefault: true).Single();

        if (folder is null) Assert.Equal(NativeStatus.NotNative, status.Status);
        else Assert.Equal(Path.Combine(fake.UserDir, "mod", folder, "native", "my_mod.dll"), status.Info!.DllPath);
    }

    [Fact]
    public void Approvals_compare_names_like_the_loader_ascii_only()
    {
        var sha = new string('a', 64);
        var approvals = new[] { new NativeApproval("mod/É.mod", "x.dll", sha) };

        Assert.True(NativeApprovals.Allows(approvals, "MOD/É.MOD", "X.dll", sha));
        Assert.False(NativeApprovals.Allows(approvals, "mod/é.mod", "x.dll", sha));
    }

    [Fact]
    public void Approving_fails_rather_than_drop_approvals_it_cannot_read()
    {
        using var fake = new FakeInstall();
        var sha = new string('a', 64);
        NativeApprovals.Approve(fake.UserDir, [new("mod/x.mod", "x.dll", sha)]);
        using (new FileStream(NativeApprovals.FileIn(fake.UserDir), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => NativeApprovals.Approve(fake.UserDir, [new("mod/y.mod", "y.dll", sha)]));

        Assert.True(NativeApprovals.Allows(NativeApprovals.Load(fake.UserDir), "mod/x.mod", "x.dll", sha));
    }

    [Fact]
    public void Apply_carries_on_with_a_corrupt_approvals_file_and_counts_what_it_left_out()
    {
        using var fake = new FakeInstall();
        AddNative(fake, "fresh");
        fake.Write("user/snl/approved.json", "{");
        var svc = Create(fake);

        var result = svc.Apply(ListOf("local", "fresh"));

        Assert.Equal(new[] { "mod/local.mod" }, DlcLoadFile.Read(fake.UserDir).EnabledMods);
        Assert.Equal(1, result.NativeLeftOut);
    }

    [Fact]
    public void UserDirIsDefault_compares_folders_not_spellings()
    {
        using var fake = new FakeInstall();
        var svc = Create(fake);

        svc.DefaultUserDir = () => fake.UserDir.ToUpperInvariant() + Path.DirectorySeparatorChar;
        Assert.True(svc.UserDirIsDefault);
        svc.DefaultUserDir = () => Path.Combine(fake.Root, "elsewhere");
        Assert.False(svc.UserDirIsDefault);
    }

    // ---- order hints ----

    static InstalledMod Mod(string name, string[]? after = null, string[]? before = null) =>
        new($"local:{name}.mod", name, $"mod/{name}.mod", null, null, null, "", ModSource.Local, [],
            Native: after is null && before is null ? null
                : new NativeInfo(new NativeManifest("x", name, "x.dll", null, null, null, null, after ?? [], before ?? []), null, null, null, false));

    static List<ModListEntry> Entries(params string[] names) =>
        names.Select(n => new ModListEntry($"local:{n}.mod", n, $"mod/{n}.mod", null)).ToList();

    [Theory]
    [InlineData("a,b,c", "b", "", "a,b,c,new")]        // after only: the end is already after it
    [InlineData("a,b,c", "", "b", "a,new,b,c")]        // before b
    [InlineData("a,b,c", "a", "c", "a,b,new,c")]       // between: as late as allowed
    [InlineData("a,b,c", "c", "a", "a,b,c,new")]       // impossible: load_after wins
    [InlineData("a,b,c", "zzz", "B", "a,new,b,c")]     // unknown names are ignored, names match without case
    public void AddRange_places_a_native_mod_by_its_hints(string list, string after, string before, string expected)
    {
        var entries = Entries(list.Split(','));
        static string[] Names(string s) => s.Length == 0 ? [] : s.Split(',');

        ModListEditor.AddRange(entries, [Mod("new", Names(after), Names(before))]);

        Assert.Equal(expected, string.Join(",", entries.Select(e => e.Name)));
    }

    [Fact]
    public void AddRange_still_appends_mods_without_hints()
    {
        var entries = Entries("a");

        Assert.Equal(2, ModListEditor.AddRange(entries, [Mod("b"), Mod("a"), Mod("c")]));

        Assert.Equal("a,b,c", string.Join(",", entries.Select(e => e.Name)));
    }
}
