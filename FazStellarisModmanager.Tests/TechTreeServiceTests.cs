using System.IO.Compression;
using FazStellarisModmanager.Core;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class TechTreeServiceTests
{
    static (FakeInstall Fake, ModManagerService Manager, TechTreeService Tree) Create()
    {
        var fake = new FakeInstall();
        fake.Write("lib/steamapps/common/Stellaris/common/technology/00_t.txt", "tech_a = { area = physics tier = 0 start_tech = yes }\n");
        fake.Write("user/mod/local/common/technology/zz_local.txt", "tech_l = { area = society tier = 1 prerequisites = { \"tech_a\" } }\n");
        var icon = Path.Combine(fake.GameDir, "gfx", "interface", "icons", "technologies", "tech_a.dds");
        Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
        File.WriteAllBytes(icon, DdsBuilder.Bgra32(1, 1, (9, 9, 9, 255)));
        var paths = new AppPaths(fake.DataDir);
        SettingsStore.Save(paths.Settings, new AppSettings(UserDir: fake.UserDir));
        var manager = new ModManagerService(paths, _ => fake.GameDir);
        return (fake, manager, new TechTreeService(manager));
    }

    [Fact]
    public async Task Builds_the_current_game_tree_with_mod_sources_and_icons()
    {
        var (fake, _, tree) = Create();
        using var _cleanup = fake;

        var choices = tree.Choices();
        await tree.BuildAsync(choices[0]);

        await tree.IconsReady;
        var current = tree.Current!;
        Assert.Equal("Current game (dlc_load.json)", current.Label);
        Assert.Equal(new[] { "tech_a", "tech_l" }, current.Database.Techs.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("Local Mod", current.Database.Techs["tech_l"].Source.SourceName);
        Assert.StartsWith("data:image/png;base64,", tree.IconUri(current.Database.Techs["tech_a"]));
        Assert.Null(tree.IconUri(current.Database.Techs["tech_l"]));
        Assert.False(tree.IsBuilding);
        Assert.Null(tree.Progress);
    }

    [Fact]
    public async Task Perks_have_icons_and_the_card_its_pictures()
    {
        var (fake, _, tree) = Create();
        using var _cleanup = fake;
        fake.Write("user/mod/local/common/ascension_perks/00.txt",
            "ap_x = { possible = { has_ascension_perk = ap_y } on_enabled = { give_technology = tech_a } }\nap_y = { }\nap_z = { on_enabled = { give_technology = tech_a } }\n");
        void Picture(string rel)
        {
            var path = Path.Combine(fake.GameDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, DdsBuilder.Bgra32(1, 1, (9, 9, 9, 255)));
        }
        Picture("gfx/interface/icons/ascension_perks/ap_x.dds");
        Picture("gfx/interface/icons/ascension_perks/ap_y.dds");
        Picture("gfx/interface/flags/empire_flag_64_frame.dds");
        Assert.Null(tree.PerkIconUri("ap_x"));
        Assert.Null(tree.PerkArtUri(PerkArt.Frame));

        await tree.BuildAsync(tree.Choices()[0]);
        await tree.IconsReady;

        Assert.StartsWith("data:image/png;base64,", tree.PerkIconUri("ap_x"));
        Assert.StartsWith("data:image/png;base64,", tree.PerkIconUri("AP_Y"));      // needed by ap_x
        Assert.Null(tree.PerkIconUri("ap_z"));
        Assert.StartsWith("data:image/png;base64,", tree.PerkArtUri(PerkArt.Frame));
        Assert.Null(tree.PerkArtUri(PerkArt.Background));                              // not in this game folder
    }

    // Faz Addons as Apply leaves it: mod/faz_addons.mod and its folder with a custom tech; dlc_load.json loads it last when listed.
    static void AddFazAddons(FakeInstall fake, bool listed)
    {
        var q = (char)34;
        fake.Write("user/mod/faz_addons.mod", $"name={q}Faz Addons{q}{(char)10}path={q}mod/faz_addons{q}{(char)10}");
        fake.Write("user/mod/faz_addons/common/technology/zzzzz_faz_addons_tech.txt", $"tech_faz_x = {{ area = society tier = 1 prerequisites = {{ {q}tech_a{q} }} }}{(char)10}");
        fake.Write("user/dlc_load.json", listed
            ? """{"disabled_dlcs":[],"enabled_mods":["mod/local.mod","mod/faz_addons.mod"]}"""
            : """{"disabled_dlcs":[],"enabled_mods":["mod/local.mod"]}""");
    }

    [Fact]
    public async Task The_current_game_tree_shows_Faz_Addons_techs_when_dlc_load_lists_it()
    {
        var (fake, _, tree) = Create();
        using var _cleanup = fake;
        AddFazAddons(fake, listed: true);

        await tree.BuildAsync(tree.Choices()[0]);

        var current = tree.Current!;
        Assert.Equal(new[] { "Base game", "Local Mod", "Faz Addons" }, current.Sources.Select(s => s.Name));
        Assert.Equal("Faz Addons", current.Database.Techs["tech_faz_x"].Source.SourceName);
        Assert.Contains("tech_l", current.Database.Techs.Keys);
    }

    [Fact]
    public async Task Faz_Addons_techs_are_left_out_when_dlc_load_does_not_list_it_and_from_saved_lists()
    {
        var (fake, manager, tree) = Create();
        using var _cleanup = fake;
        AddFazAddons(fake, listed: false);

        await tree.BuildAsync(tree.Choices()[0]);

        Assert.Equal(new[] { "Base game", "Local Mod" }, tree.Current!.Sources.Select(s => s.Name));
        Assert.DoesNotContain("tech_faz_x", tree.Current.Database.Techs.Keys);

        AddFazAddons(fake, listed: true);
        manager.Lists.Save(new ModList("Saved", [new ModListEntry("local:local.mod", "Local Mod", "mod/local.mod", null)], []));
        await tree.BuildAsync(new TechTreeChoice("Saved", "Saved"));

        Assert.Equal(new[] { "Base game", "Local Mod" }, tree.Current!.Sources.Select(s => s.Name));
        Assert.DoesNotContain("tech_faz_x", tree.Current.Database.Techs.Keys);
    }

    [Fact]
    public async Task Saved_lists_are_offered_and_build_their_own_tree()
    {
        var (fake, manager, tree) = Create();
        using var _cleanup = fake;
        manager.Lists.Save(new ModList("Vanilla", [], []));

        var choices = tree.Choices();
        Assert.Equal(new[] { "Current game (dlc_load.json)", "Vanilla" }, choices.Select(c => c.Label));
        await tree.BuildAsync(choices[1]);

        Assert.Equal("Vanilla", tree.Current!.Label);
        Assert.Equal(new[] { "tech_a" }, tree.Current.Database.Techs.Keys);
    }

    [Fact]
    public async Task Missing_saved_list_throws_and_keeps_the_previous_tree()
    {
        var (fake, _, tree) = Create();
        using var _cleanup = fake;
        await tree.BuildAsync(tree.Choices()[0]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => tree.BuildAsync(new TechTreeChoice("Gone", "Gone")));

        Assert.Equal("Current game (dlc_load.json)", tree.Current!.Label);
    }

    [Fact]
    public void IconUri_is_null_without_a_tree_and_does_not_throw()
    {
        var (fake, _, tree) = Create();
        using var _cleanup = fake;

        Assert.Null(tree.IconUri(new Tech("tech_a", "A", null, TechArea.Physics, 0, null, "", [], false, false, false, false, "tech_a", [], new TechSourceRef("x", true, "f"), [], TechDetails.Empty)));
    }

    [Fact]
    public async Task Rebuilding_disposes_the_old_trees_zip_sources()
    {
        var (fake, manager, tree) = Create();
        using var _cleanup = fake;
        fake.Write("user/mod/zipmod.mod", "name=\"Zip\"\narchive=\"mod/zipmod.zip\"\n");
        var zipPath = Path.Combine(fake.UserDir, "mod", "zipmod.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("common/technology/zz_zip.txt");
            using var w = new StreamWriter(entry.Open());
            w.Write("tech_z = { area = engineering tier = 0 start_tech = yes }\n");
        }
        manager.Lists.Save(new ModList("Zipped", [new ModListEntry("local:zipmod.mod", "Zip", "mod/zipmod.mod", null)], []));

        await tree.BuildAsync(new TechTreeChoice("Zipped", "Zipped"));
        var first = tree.Current!;
        Assert.Contains("tech_z", first.Database.Techs.Keys);
        var zipSource = first.Sources.Single(s => !s.IsBaseGame && s.Exists("common/technology/zz_zip.txt"));

        await tree.BuildAsync(tree.Choices()[0]);

        Assert.Throws<ObjectDisposedException>(() => zipSource.Exists("common/technology/zz_zip.txt"));
    }

    [Fact]
    public void Prune_deletes_old_pngs_and_keeps_fresh_ones()
    {
        using var tmp = new TempDir();
        var dir = tmp.Mkdir("cache");
        var oldPng = Path.Combine(dir, "old.png");
        var freshPng = Path.Combine(dir, "fresh.png");
        File.WriteAllBytes(oldPng, [1]);
        File.WriteAllBytes(freshPng, [1]);
        File.SetLastWriteTimeUtc(oldPng, DateTime.UtcNow.AddDays(-90));
        File.SetLastWriteTimeUtc(freshPng, DateTime.UtcNow.AddDays(-1));

        new IconCache(dir).Prune(TimeSpan.FromDays(60));

        Assert.False(File.Exists(oldPng));
        Assert.True(File.Exists(freshPng));
    }

    [Fact]
    public async Task Prewarms_unlock_and_bonus_icons()
    {
        var fake = new FakeInstall();
        using var _cleanup = fake;
        fake.Write("lib/steamapps/common/Stellaris/common/technology/00_t.txt", "tech_a = { area = physics start_tech = yes modifier = { army_damage_mult = 0.05 } }\n");
        fake.Write("lib/steamapps/common/Stellaris/common/component_templates/00_c.txt",
            "weapon_component_template = { key = \"LASER_X\" icon = \"GFX_laser_x\" icon_frame = 2 prerequisites = { \"tech_a\" } }\n");
        fake.Write("lib/steamapps/common/Stellaris/interface/x.gfx",
            "spriteTypes = { spriteType = { name = \"GFX_laser_x\" texturefile = \"gfx/interface/icons/ship_parts/laser.dds\" noOfFrames = 2 } }\n");
        void Dds(string rel, byte[] bytes)
        {
            var path = Path.Combine(fake.GameDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
        Dds("gfx/interface/icons/ship_parts/laser.dds", DdsBuilder.Bgra32(2, 1, (1, 1, 1, 255), (2, 2, 2, 255)));
        Dds("gfx/interface/icons/modifiers/mod_army_damage_mult.dds", DdsBuilder.Bgra32(1, 1, (3, 3, 3, 255)));
        var paths = new AppPaths(fake.DataDir);
        SettingsStore.Save(paths.Settings, new AppSettings(UserDir: fake.UserDir));
        var tree = new TechTreeService(new ModManagerService(paths, _ => fake.GameDir));

        await tree.BuildAsync(tree.Choices()[0]);
        await tree.IconsReady;

        var db = tree.Current!.Database;
        var unlock = Assert.Single(db.Unlocks("tech_a"));
        Assert.StartsWith("data:image/png;base64,", tree.UnlockIconUri(unlock));
        var bonus = Assert.Single(db.Techs["tech_a"].Details.Bonuses);
        Assert.StartsWith("data:image/png;base64,", tree.BonusIconUri(bonus));
    }

    [Fact]
    public async Task Event_pictures_are_decoded_once_and_a_missing_picture_is_retried()
    {
        var fake = new FakeInstall();
        using var _cleanup = fake;
        fake.Write("lib/steamapps/common/Stellaris/common/technology/00_t.txt", "tech_a = { area = physics start_tech = yes }");
        fake.Write("lib/steamapps/common/Stellaris/events/e.txt",
            "country_event = { id = e.1 picture = GFX_evt_x option = { give_technology = { tech = tech_a } } }");
        fake.Write("lib/steamapps/common/Stellaris/interface/e.gfx",
            "spriteTypes = { spriteType = { name = \"GFX_evt_x\" texturefile = \"gfx/event_pictures/x.dds\" } }");
        var paths = new AppPaths(fake.DataDir);
        SettingsStore.Save(paths.Settings, new AppSettings(UserDir: fake.UserDir));
        var tree = new TechTreeService(new ModManagerService(paths, _ => fake.GameDir));
        await tree.BuildAsync(tree.Choices()[0]);
        var ev = tree.Current!.Database.Event("e.1")!;

        Assert.Null(await tree.EventPictureAsync(ev));

        var dds = Path.Combine(fake.GameDir, "gfx", "event_pictures", "x.dds");
        Directory.CreateDirectory(Path.GetDirectoryName(dds)!);
        File.WriteAllBytes(dds, DdsBuilder.Bgra32(1, 1, (5, 5, 5, 255)));
        var both = await Task.WhenAll(tree.EventPictureAsync(ev), tree.EventPictureAsync(ev));

        Assert.StartsWith("data:image/png;base64,", both[0]);
        Assert.Equal(both[0], both[1]);
    }
}
