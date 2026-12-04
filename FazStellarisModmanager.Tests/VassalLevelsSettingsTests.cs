using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

/// <summary>The settings model of subject type bonuses and levels: value equality, the JSON round trip and the store dropping nulls.</summary>
public class VassalLevelsSettingsTests
{
    const string Basic = "resource_subsidies_basic";

    static SubjectType Mining() => new("preset_faz_mining", "Mining Concession", "Mines for the overlord.", "It digs.",
        "GFX_diplomacy_status_is_tributary", "preset_tributary",
        Contribution: [new GroupRange(Basic, 0.3, 0.75, 0.3)],
        SubjectBonuses: [new Bonus("pop_happiness", 0.1), new Bonus("ship_speed_mult", -0.05)],
        OverlordBonuses: [new Bonus("country_unity_produces_mult", 0.05), new Bonus("country_resource_max_add", 100, Once: true)],
        Levels: new SubjectLevels("bulwark", "ethic_materialist", "ethic_spiritualist",
        [
            new SubjectLevel(Subject: [new Bonus("pop_happiness", 0.05)]),
            new SubjectLevel(10, [new Bonus("pop_happiness", 0.1)], [new Bonus("country_unity_produces_mult", 0.02)], [new GroupRange(Basic, 0.3, 0.6)]),
            new SubjectLevel(30, Contribution: [new GroupRange(Basic, 0.2, 0.45)]),
        ]));

    static AddonSettings Settings() => new(Enabled: true, VassalTerms: new VassalTermsSettings(
        Types: [Mining()],
        BaseTypeEdits: [new TypeEdit("preset_bulwark", [new GroupRange(Basic, -0.3, 0.6, 0.1)],
            [new LevelRanges(2, [new GroupRange(Basic, -0.45, 0.45)]), new LevelRanges(3, [new GroupRange(Basic, -0.6, 0.3)])])]));

    [Fact]
    public void Bonuses_and_levels_round_trip()
    {
        using var tmp = new TempDir();
        var file = Path.Combine(tmp.Path, "addons.json");

        AddonSettingsStore.Save(file, Settings());
        var back = AddonSettingsStore.Load(file);

        Assert.Equal(Settings(), back);
        var type = Assert.Single(back.VassalTerms!.Types!);
        Assert.Equal(new Bonus("country_resource_max_add", 100, true), type.OverlordBonuses![1]);
        Assert.Equal(("bulwark", "ethic_materialist", "ethic_spiritualist", 3), (type.Levels!.Icon, type.Levels.LikedEthic, type.Levels.DislikedEthic, type.Levels.Steps!.Count));
        Assert.Equal((10.0, new GroupRange(Basic, 0.3, 0.6)), (type.Levels.Steps[1].Years, type.Levels.Steps[1].Contribution![0]));
        Assert.Null(type.Levels.Steps[0].Contribution);
        var edit = Assert.Single(back.VassalTerms.BaseTypeEdits!);
        Assert.Equal([2, 3], edit.Levels!.Select(l => l.Level));
        Assert.Equal(new GroupRange(Basic, -0.6, 0.3), edit.Levels![1].Contribution[0]);
    }

    [Fact]
    public void A_type_without_bonuses_or_levels_writes_none_of_them()
    {
        using var tmp = new TempDir();
        var file = Path.Combine(tmp.Path, "addons.json");

        AddonSettingsStore.Save(file, new AddonSettings(VassalTerms: new VassalTermsSettings(Types: [Mining() with { SubjectBonuses = null, OverlordBonuses = null, Levels = null }])));
        var text = File.ReadAllText(file);

        Assert.DoesNotContain("SubjectBonuses", text);
        Assert.DoesNotContain("OverlordBonuses", text);
        Assert.DoesNotContain("Levels", text);
        Assert.Null(AddonSettingsStore.Load(file).VassalTerms!.Types![0].Levels);
    }

    [Fact]
    public void Bonuses_and_levels_compare_by_value_with_lists_in_order()
    {
        var type = Mining();
        var copy = type with
        {
            SubjectBonuses = type.SubjectBonuses!.ToArray(),
            OverlordBonuses = type.OverlordBonuses!.ToList(),
            Levels = type.Levels! with
            {
                Steps = type.Levels.Steps!.Select(s => s with
                {
                    Subject = s.Subject?.ToList(), Overlord = s.Overlord?.ToArray(), Contribution = s.Contribution?.ToList(),
                }).ToArray(),
            },
        };

        Assert.Equal(type, copy);
        Assert.Equal(type.GetHashCode(), copy.GetHashCode());
        Assert.Equal(type.Levels, copy.Levels);
        Assert.Equal(type.Levels!.GetHashCode(), copy.Levels!.GetHashCode());
        Assert.Equal(type.Levels.Steps![1].GetHashCode(), copy.Levels.Steps![1].GetHashCode());
        Assert.NotEqual(type, type with { SubjectBonuses = [.. type.SubjectBonuses!.Reverse()] });
        Assert.NotEqual(type, type with { OverlordBonuses = [type.OverlordBonuses![0] with { Once = true }, type.OverlordBonuses[1]] });
        Assert.NotEqual(type, type with { Levels = null });
        Assert.NotEqual(type, type with { Levels = type.Levels with { Icon = "scholarium" } });
        Assert.NotEqual(type, type with { Levels = type.Levels with { LikedEthic = "" } });
        Assert.NotEqual(type, type with { Levels = type.Levels with { DislikedEthic = "" } });
        Assert.NotEqual(type, type with { Levels = type.Levels with { Steps = type.Levels.Steps!.Take(2).ToList() } });
        Assert.NotEqual(type, type with { Levels = type.Levels with { Steps = [type.Levels.Steps![0], type.Levels.Steps[1] with { Years = 11 }, type.Levels.Steps[2]] } });
        Assert.NotEqual(type, type with { Levels = type.Levels with { Steps = [type.Levels.Steps![0], type.Levels.Steps[1] with { Contribution = null }, type.Levels.Steps[2]] } });
        // An empty list is the same as none.
        Assert.Equal(type with { SubjectBonuses = null, Levels = null }, type with { SubjectBonuses = [], OverlordBonuses = type.OverlordBonuses, Levels = null });
        Assert.Equal(new SubjectLevel(), new SubjectLevel(0, [], [], []));
        Assert.Equal(new SubjectLevels("bulwark"), new SubjectLevels("bulwark", Steps: []));
    }

    [Fact]
    public void Type_edits_compare_by_value_including_their_levels()
    {
        var edit = Settings().VassalTerms!.BaseTypeEdits![0];
        var copy = edit with { Levels = edit.Levels!.Select(l => l with { Contribution = l.Contribution.ToArray() }).ToList() };

        Assert.Equal(edit, copy);
        Assert.Equal(edit.GetHashCode(), copy.GetHashCode());
        Assert.Equal(edit.Levels![0].GetHashCode(), copy.Levels![0].GetHashCode());
        Assert.NotEqual(edit, edit with { Levels = null });
        Assert.NotEqual(edit, edit with { Levels = [edit.Levels![0]] });
        Assert.NotEqual(edit, edit with { Levels = [edit.Levels![0] with { Level = 3 }, edit.Levels[1]] });
        Assert.NotEqual(edit, edit with { Levels = [edit.Levels![0] with { Contribution = [new GroupRange(Basic, -0.45, 0.4)] }, edit.Levels[1]] });
        Assert.Equal(edit with { Levels = [] }, edit with { Levels = null });
        Assert.Equal(Settings(), Settings() with { VassalTerms = Settings().VassalTerms! with { BaseTypeEdits = [copy] } });
    }

    [Fact]
    public void Nulls_in_bonuses_levels_and_level_ranges_are_dropped_on_load()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """
            { "Enabled": true, "VassalTerms": {
                "Types": [ { "Key": "preset_faz_x", "Name": "X", "Description": "", "Flavor": "", "Icon": "GFX_x", "CopiedFrom": "",
                    "SubjectBonuses": [ null, { "Modifier": null, "Value": 1 }, { "Modifier": "pop_happiness", "Value": 0.1 } ],
                    "OverlordBonuses": [ null ],
                    "Levels": { "Icon": null, "LikedEthic": null, "DislikedEthic": null, "Steps": [ null,
                        { "Years": 0, "Subject": [ null ], "Overlord": [ null, { "Modifier": "a", "Value": 2, "Once": true } ],
                          "Contribution": [ null, { "Group": null, "Min": 0, "Max": 0.5 } ] },
                        { "Years": 5, "Subject": null, "Overlord": [], "Contribution": [ null ] } ] } },
                  { "Key": "preset_faz_y", "Name": "Y", "Description": "", "Flavor": "", "Icon": "GFX_y", "CopiedFrom": "", "Levels": { "Icon": "bulwark", "Steps": [ null ] } } ],
                "BaseTypeEdits": [ { "Type": "preset_bulwark", "Contribution": [],
                    "Levels": [ null, { "Level": 2, "Contribution": null }, { "Level": 3, "Contribution": [ null, { "Group": null, "Min": 0, "Max": 0.5 } ] } ] } ] } }
            """);

        var v = AddonSettingsStore.Load(file).VassalTerms!;

        var x = v.Types![0];
        Assert.Equal([new Bonus("", 1), new Bonus("pop_happiness", 0.1)], x.SubjectBonuses!);
        Assert.Null(x.OverlordBonuses);
        Assert.Equal(("", "", ""), (x.Levels!.Icon, x.Levels.LikedEthic, x.Levels.DislikedEthic));
        Assert.Equal(2, x.Levels.Steps!.Count);
        var first = x.Levels.Steps[0];
        Assert.Null(first.Subject);
        Assert.Equal([new Bonus("a", 2, true)], first.Overlord!);
        Assert.Equal([new GroupRange("", 0, 0.5)], first.Contribution!);
        Assert.Equal((5.0, null, null, null), (x.Levels.Steps[1].Years, x.Levels.Steps[1].Subject, x.Levels.Steps[1].Overlord, x.Levels.Steps[1].Contribution));
        // Levels with only null steps stay, with no steps (the validator reports that).
        Assert.NotNull(v.Types[1].Levels);
        Assert.Null(v.Types[1].Levels!.Steps);
        // A level entry left without ranges counts as none, so it goes.
        var edit = Assert.Single(v.BaseTypeEdits!);
        var level = Assert.Single(edit.Levels!);
        Assert.Equal(3, level.Level);
        Assert.Equal([new GroupRange("", 0, 0.5)], level.Contribution);
    }

    [Fact]
    public void Missing_level_fields_take_the_defaults()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """
            { "VassalTerms": { "Types": [ { "Key": "preset_faz_x", "Name": "X", "Description": "", "Flavor": "", "Icon": "GFX_x", "CopiedFrom": "",
                "Levels": { "Icon": "scholarium", "Steps": [ { }, { "Years": 12 } ] } } ],
              "BaseTypeEdits": [ { "Type": "preset_bulwark", "Contribution": [], "Levels": [ { "Level": 2 } ] } ] } }
            """);

        var v = AddonSettingsStore.Load(file).VassalTerms!;

        Assert.Equal(new SubjectLevels("scholarium", Steps: [new SubjectLevel(), new SubjectLevel(12)]), v.Types![0].Levels);
        Assert.Null(v.BaseTypeEdits![0].Levels); // a level entry without ranges counts as none
    }
}
