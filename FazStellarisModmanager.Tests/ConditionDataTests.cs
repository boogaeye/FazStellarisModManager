using FazStellarisModmanager.Core.Conditions;
using FazStellarisModmanager.Core.Saves;
using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Core.Descriptors;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public sealed class ConditionDataTests : IDisposable
{
    readonly TempDir _tmp = new();
    readonly List<ContentSource> _sources;

    public ConditionDataTests()
    {
        _tmp.Write("base/common/graphical_culture/00.txt", """
            mammalian_01 = { ship_kinds = { default_ship tiyanki } }
            bio_01 = { ship_kinds = { bio_ship } fallback = mammalian_01 }
            old_01 = { fallback = mammalian_01 }
            """);
        _tmp.Write("base/common/species_classes/00.txt", "MAM = { archetype = BIOLOGICAL }\nROBOT = { archetype = ROBOT }\nODD = { portraits = { } }\n");
        _tmp.Write("base/common/scripted_variables/00.txt", "@same = a_flag\n@argued = 1\n");
        _tmp.Write("base/common/technology/00.txt", """
            tech_a = { area = physics tier = 0 cost = 1 potential = { is_nomadic = no } }
            tech_b = { area = physics tier = 0 cost = 1 }
            tech_script = { area = physics tier = 0 cost = 1 inline_script = { script = technology/repeatable } }
            tech_script_too = { area = physics tier = 0 cost = 1 inline_script = technology/icon potential = { is_nomadic = no } }
            """);
        _tmp.Write("mod/common/graphical_culture/zz.txt", "mammalian_01 = { ship_kinds = { default_ship bio_ship } }\n");
        _tmp.Write("mod/common/species_classes/zz.txt", "MOD = { archetype = LITHOID }\nROBOT = { archetype = MACHINE }\n");
        _tmp.Write("mod/common/scripted_variables/zz.txt", "@same = a_flag\n@argued = 2\n@mine = m_flag\n");
        _sources =
        [
            ContentSource.FromPath("Base", Path.Combine(_tmp.Path, "base"), isBaseGame: true),
            ContentSource.FromPath("Mod", Path.Combine(_tmp.Path, "mod")),
        ];
    }

    public void Dispose()
    {
        foreach (var s in _sources) s.Dispose();
        _tmp.Dispose();
    }

    [Fact]
    public void Ship_kinds_and_archetypes_come_from_game_and_mods_and_the_last_wins()
    {
        var data = TechDatabase.Build(_sources).ConditionData;
        Assert.Equal(["bio_ship", "default_ship"], data.ShipCategories!["MAMMALIAN_01"].Order());
        Assert.Equal(["bio_ship"], data.ShipCategories["bio_01"]);
        Assert.False(data.ShipCategories.ContainsKey("old_01"));
        Assert.Equal("BIOLOGICAL", data.Archetypes!["mam"]);
        Assert.Equal("MACHINE", data.Archetypes["ROBOT"]);
        Assert.Equal("LITHOID", data.Archetypes["MOD"]);
        Assert.False(data.Archetypes.ContainsKey("ODD"));
    }

    [Fact]
    public void Constants_that_files_disagree_on_are_left_out()
    {
        var constants = TechDatabase.Build(_sources).ConditionData.Constants!;
        Assert.Equal("a_flag", constants["same"]);
        Assert.Equal("m_flag", constants["mine"]);
        Assert.False(constants.ContainsKey("argued"));
    }

    [Fact]
    public void Technologies_are_known_with_and_without_conditions()
    {
        var data = TechDatabase.Build(_sources).ConditionData;
        Assert.Equal("is_nomadic", Assert.Single(data.TechPotential!.Invoke("TECH_A")!.Entries).Key);
        Assert.Empty(data.TechPotential("tech_b")!.Entries);
        Assert.Null(data.TechPotential("tech_c"));
    }

    [Fact]
    public void Conditions_that_may_come_from_an_inline_script_are_not_known()
    {
        var data = TechDatabase.Build(_sources).ConditionData;
        Assert.Null(data.TechPotential!("tech_script"));
        Assert.Equal("is_nomadic", Assert.Single(data.TechPotential("tech_script_too")!.Entries).Key);
    }

    [Fact]
    public void The_database_has_the_checker_ready()
    {
        var db = TechDatabase.Build(_sources);
        static HashSet<string> Set(params string[] items) => new(items, StringComparer.OrdinalIgnoreCase);
        var facts = new EmpireFacts(Set(), Set("a_flag"), Set(), Set(), Set(), Set(), Set(), null, null, "default", Set(), true,
            Standing: new CountryStanding("bio_01", false, new Dictionary<string, double>(), [], [], false, false, false, false, false, "MAM", []));
        Assert.Equal(Truth.True, db.Conditions.Evaluate(ParadoxScriptParser.Parse(
            "uses_ship_category = bio_ship can_research_technology = tech_a has_country_flag = @same founder_species = { is_archetype = BIOLOGICAL }"), facts).Result);
    }
}
