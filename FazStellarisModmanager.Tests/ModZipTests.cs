using FazStellarisModmanager.Core.Install;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public sealed class ModZipTests : IDisposable
{
    readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    ZipContents Read(params (string, string)[] entries) => Read("drop.zip", entries);

    ZipContents Read(string zipName, params (string, string)[] entries) =>
        ModZip.Read(TestZip.Create(Path.Combine(_dir.Path, zipName), entries));

    static string Descriptor(string name, string? path = null) =>
        $"name=\"{name}\"\nversion=\"1.2\"\n" + (path is null ? "" : $"path=\"{path}\"\n");

    [Fact]
    public void A_descriptor_beside_its_folder_is_a_mod()
    {
        var zip = Read(("x.mod", Descriptor("X Mod", "mod/x")), ("x/descriptor.mod", Descriptor("X Mod")), ("x/common/a.txt", "a"));

        var mod = Assert.Single(zip.Mods);
        Assert.Equal(("x", "x", "X Mod", "1.2", "x/"), (mod.File, mod.Folder, mod.Name, mod.Version, mod.Prefix));
        Assert.False(mod.HasCode);
        Assert.Equal(0, zip.OtherFiles);
        Assert.Empty(zip.Skipped);
    }

    [Fact]
    public void Wrapper_folders_are_fine_and_files_outside_the_mods_are_counted()
    {
        var zip = Read(
            ("README.txt", "r"), ("2 - game folder/version.dll", "d"),
            ("1 - copy into the Stellaris mod folder/a.mod", Descriptor("A", "mod/a")), ("1 - copy into the Stellaris mod folder/a/common/a.txt", "a"),
            ("1 - copy into the Stellaris mod folder/b.mod", Descriptor("B", "mod/b")), ("1 - copy into the Stellaris mod folder/b/native/mod.json", "{}"));

        Assert.Equal([("a", "1 - copy into the Stellaris mod folder/a/", false), ("b", "1 - copy into the Stellaris mod folder/b/", true)],
            zip.Mods.Select(m => (m.Folder, m.Prefix, m.HasCode)));
        Assert.Equal(2, zip.OtherFiles);
    }

    [Theory]
    [InlineData("C:/Users/friend/Documents/Paradox Interactive/Stellaris/mod/y")]
    [InlineData(@"C:\Users\friend\Documents\Paradox Interactive\Stellaris\mod\y")]
    public void The_folder_may_have_another_name_than_the_descriptor(string path)
    {
        var mod = Assert.Single(Read(("x.mod", Descriptor("X", path)), ("y/common/a.txt", "a")).Mods);

        Assert.Equal(("x", "y", "y/"), (mod.File, mod.Folder, mod.Prefix));
    }

    [Fact]
    public void A_folder_deeper_in_the_mod_folder_is_found_through_the_path()
    {
        var mod = Assert.Single(Read(("a.mod", Descriptor("A", "C:/Games/Stellaris/mod/pack/a")), ("pack/a/common/a.txt", "a")).Mods);

        Assert.Equal(("a", "a", "pack/a/"), (mod.File, mod.Folder, mod.Prefix));
    }

    [Fact]
    public void A_folder_with_its_own_descriptor_is_a_mod_and_the_ones_inside_it_are_not()
    {
        var zip = Read(("wrap/pack/descriptor.mod", Descriptor("Pack")), ("wrap/pack/parts/one/descriptor.mod", Descriptor("One")),
            ("wrap/pack/dist/two.mod", Descriptor("Two", "mod/two")), ("wrap/pack/dist/two/a.txt", "a"));

        var mod = Assert.Single(zip.Mods);
        Assert.Equal(("pack", "pack", "Pack", "wrap/pack/"), (mod.File, mod.Folder, mod.Name, mod.Prefix));
    }

    [Theory]
    [InlineData("My Mod.zip")]
    [InlineData("My Mod (1).zip")] // downloaded a second time
    public void A_descriptor_at_the_top_makes_the_whole_zip_the_mod(string zipName)
    {
        var mod = Assert.Single(Read(zipName, ("descriptor.mod", Descriptor("Mine")), ("common/a.txt", "a")).Mods);

        Assert.Equal(("My Mod", "My Mod", "Mine", ""), (mod.File, mod.Folder, mod.Name, mod.Prefix));
    }

    [Fact]
    public void Workshop_mods_and_faz_addons_are_skipped_with_a_reason()
    {
        var zip = Read(
            ("ugc_1.mod", Descriptor("Shop", "mod/ugc_1")), ("ugc_1/descriptor.mod", Descriptor("Shop")),
            ("faz_addons.mod", Descriptor("Faz Addons", "mod/faz_addons")), ("faz_addons/common/a.txt", "a"),
            ("ugc_2.mod", Descriptor("Elsewhere", "D:/steamapps/workshop/content/281990/2")), // as in a real mod folder: the content is in Steam's
            ("mine.mod", Descriptor("Mine", "mod/mine")), ("mine/common/a.txt", "a"));

        Assert.Equal("Mine", Assert.Single(zip.Mods).Name);
        Assert.Equal(3, zip.Skipped.Count);
        Assert.Contains(zip.Skipped, s => s.StartsWith("Shop"));
        Assert.Contains("Elsewhere (a Workshop mod: get it from Steam)", zip.Skipped);
        Assert.Contains(zip.Skipped, s => s.StartsWith("Faz Addons"));
        Assert.Equal(0, zip.OtherFiles);
    }

    [Fact]
    public void Two_mods_for_the_same_folder_are_not_both_installed()
    {
        var zip = Read(("new/x.mod", Descriptor("New")), ("new/x/a.txt", "a"), ("old/x.mod", Descriptor("Old")), ("old/x/a.txt", "a"));

        Assert.Equal("New", Assert.Single(zip.Mods).Name);
        Assert.StartsWith("Old", Assert.Single(zip.Skipped));
    }

    [Fact]
    public void Repository_files_are_not_mods_and_not_counted()
    {
        var zip = Read(("x.mod", Descriptor("X")), ("x/a.txt", "a"), (".git/HEAD", "h"), (".backup/descriptor.mod", Descriptor("Old")));

        Assert.Equal("X", Assert.Single(zip.Mods).Name);
        Assert.Equal(0, zip.OtherFiles);
    }

    [Fact]
    public void Backslash_entry_names_work()
    {
        var mod = Assert.Single(Read((@"x.mod", Descriptor("X")), (@"x\common\a.txt", "a")).Mods);

        Assert.Equal("x/", mod.Prefix);
    }

    [Fact]
    public void Without_a_mod_it_says_so()
    {
        var ex = Assert.Throws<InvalidDataException>(() => Read(("notes.txt", "n"), ("lost.mod", Descriptor("Lost", "mod/lost"))));

        Assert.Equal("No mod was found in this zip.", ex.Message);
    }

    [Fact]
    public void Something_that_is_not_a_zip_is_refused()
    {
        var file = _dir.Write("fake.zip", "hello");

        Assert.Throws<InvalidDataException>(() => ModZip.Read(file));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("x/../../evil.txt")]
    [InlineData(@"x\..\..\evil.txt")]
    [InlineData("x/.. /evil.txt")] // Windows drops the space
    [InlineData("C:/evil.txt")]
    [InlineData("/evil.txt")]
    [InlineData("//server/share/evil.txt")]
    [InlineData("x/a.txt:stream")]
    public void A_path_that_leaves_the_folder_refuses_the_whole_zip(string entry)
    {
        var ex = Assert.Throws<InvalidDataException>(() => Read(("x.mod", Descriptor("X")), ("x/a.txt", "a"), (entry, "evil")));

        Assert.StartsWith("This zip was refused", ex.Message);
    }

    [Fact]
    public void Files_named_with_leading_dots_are_allowed()
    {
        Assert.Single(Read(("x.mod", Descriptor("X")), ("x/common/...MECR_x.txt", "a"), ("./x/b.txt", "b")).Mods);
    }
}
