using FazStellarisModmanager.Core;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class AddonSettingsStoreTests
{
    static AddonSettings Sample() => new(Enabled: true, new MarketplaceSettings(
        MaxBaseAmounts: 1000, TradeFeeBase: 0.2, MinFluctuation: -50,
        Resources: new Dictionary<string, ResourceOverride>
        {
            ["nuclei_soup"] = new(OnMarket: true, MarketAmount: 10, MarketPrice: 120),
            ["minerals"] = new(BaseStorage: 30000, AiTrades: false, Tradable: false),
        }));

    [Fact]
    public void Addons_path_is_under_root() =>
        Assert.Equal(@"C:\data\addons.json", new AppPaths(@"C:\data").Addons);

    [Fact]
    public void Missing_file_gives_the_defaults_with_addons_off()
    {
        using var tmp = new TempDir();

        var s = AddonSettingsStore.Load(Path.Combine(tmp.Path, "addons.json"));

        Assert.Equal(new AddonSettings(), s);
        Assert.False(s.Enabled);
    }

    [Fact]
    public void Settings_round_trip()
    {
        using var tmp = new TempDir();
        var file = Path.Combine(tmp.Path, "sub", "addons.json");

        AddonSettingsStore.Save(file, Sample());
        var back = AddonSettingsStore.Load(file);

        Assert.Equal(Sample(), back);
        Assert.Equal(1000, back.Marketplace!.MaxBaseAmounts);
        Assert.Equal(30000, back.Marketplace.Resources!["minerals"].BaseStorage);
        Assert.Null(back.Marketplace.Resources["minerals"].OnMarket);
        Assert.True(back.Marketplace.Enabled);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    public void Corrupt_files_give_the_defaults(string json)
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", json);

        Assert.Equal(new AddonSettings(), AddonSettingsStore.Load(file));
    }

    [Fact]
    public void Null_resource_entries_are_dropped_on_load()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """{ "Enabled": true, "Marketplace": { "Resources": { "energy": null, "food": { "Tradable": true } } } }""");

        var s = AddonSettingsStore.Load(file);

        Assert.True(s.Enabled);
        Assert.Equal(["food"], s.Marketplace!.Resources!.Keys);
    }

    [Fact]
    public void Settings_compare_by_value_including_the_resource_overrides()
    {
        var reordered = new AddonSettings(Enabled: true, new MarketplaceSettings(
            MaxBaseAmounts: 1000, TradeFeeBase: 0.2, MinFluctuation: -50,
            Resources: new Dictionary<string, ResourceOverride>
            {
                ["minerals"] = new(BaseStorage: 30000, AiTrades: false, Tradable: false),
                ["nuclei_soup"] = new(OnMarket: true, MarketAmount: 10, MarketPrice: 120),
            }));

        Assert.Equal(Sample(), reordered);
        Assert.Equal(Sample().GetHashCode(), reordered.GetHashCode());
        Assert.NotEqual(Sample(), reordered with { Marketplace = reordered.Marketplace! with { Resources = null } });
        Assert.Equal(new MarketplaceSettings(Resources: new Dictionary<string, ResourceOverride>()), new MarketplaceSettings());
    }

    static CustomTech PatronageTech() => new("tech_faz_patronage", "Patronage", "More subjects.", "tech_galactic_administration",
        Ethics: ["ethic_authoritarian"], Prerequisites: ["tech_galactic_administration"],
        Modifiers: [new TechModifier("divided_patrongage_max_subjects", 1), new TechModifier("country_unity_produces_mult", 0.05)],
        Perks: ["ap_a", "ap_b"], Traditions: ["tr_supremacy_finish"], Civics: ["civic_a"], Origins: ["origin_a"],
        Variables: [new TechVariable("ring_limit", 1.5), new TechVariable("ring_mode", 2, Set: true)], VariablesText: "More rings.");

    static AddonSettings WithTechs() => new(Enabled: true, Technologies: new TechnologiesSettings(Techs:
    [
        PatronageTech(),
        new CustomTech("tech_faz_rare", "Rare", "", "tech_rare", Area: "physics", Category: "particles", Tier: 2, Repeatable: false, Rare: true,
            Cost: 1200, CostPerLevel: 0, Weight: 3),
    ]));

    [Fact]
    public void Custom_techs_round_trip()
    {
        using var tmp = new TempDir();
        var file = Path.Combine(tmp.Path, "addons.json");

        AddonSettingsStore.Save(file, WithTechs());
        var back = AddonSettingsStore.Load(file);

        Assert.Equal(WithTechs(), back);
        var techs = back.Technologies!.Techs!;
        Assert.True(back.Technologies.Enabled);
        Assert.Equal(["ethic_authoritarian"], techs[0].Ethics!);
        Assert.Equal(0.05, techs[0].Modifiers![1].Value);
        Assert.Equal(("ap_b", "tr_supremacy_finish", "civic_a", "origin_a"),
            (techs[0].Perks![1], techs[0].Traditions![0], techs[0].Civics![0], techs[0].Origins![0]));
        Assert.Equal([new TechVariable("ring_limit", 1.5), new TechVariable("ring_mode", 2, Set: true)], techs[0].Variables!);
        Assert.Equal("More rings.", techs[0].VariablesText);
        Assert.Null(techs[1].Variables);
        Assert.Equal("", techs[1].VariablesText);
        Assert.Equal(("physics", 2, false, true, 1200), (techs[1].Area, techs[1].Tier, techs[1].Repeatable, techs[1].Rare, techs[1].Cost));
        Assert.Null(techs[1].Ethics);
        Assert.Null(back.Marketplace);
    }

    [Fact]
    public void The_galactic_market_stock_rule_is_on_unless_saved_off()
    {
        using var tmp = new TempDir();
        var old = tmp.Write("old.json", """{ "Enabled": true, "Marketplace": { "MaxBaseAmounts": 1000 } }""");
        var off = tmp.Write("off.json", """{ "Enabled": true, "Marketplace": { "GalacticMarketNeedsStock": false } }""");

        Assert.True(AddonSettingsStore.Load(old).Marketplace!.GalacticMarketNeedsStock);
        Assert.False(AddonSettingsStore.Load(off).Marketplace!.GalacticMarketNeedsStock);
        Assert.NotEqual(new MarketplaceSettings(), new MarketplaceSettings(GalacticMarketNeedsStock: false));
    }

    [Fact]
    public void Missing_tech_fields_take_the_defaults()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """{ "Technologies": { "Techs": [ { "Key": "tech_faz_x", "Name": "X", "Description": "", "Icon": "tech_x" } ] } }""");

        var s = AddonSettingsStore.Load(file);

        Assert.True(s.Technologies!.Enabled);
        Assert.Equal(new CustomTech("tech_faz_x", "X", "", "tech_x"), Assert.Single(s.Technologies.Techs!));
        Assert.Equal(("society", "statecraft", 5, true, 50000, 5000, 15), (s.Technologies.Techs![0].Area, s.Technologies.Techs[0].Category,
            s.Technologies.Techs[0].Tier, s.Technologies.Techs[0].Repeatable, s.Technologies.Techs[0].Cost, s.Technologies.Techs[0].CostPerLevel,
            s.Technologies.Techs[0].Weight));
    }

    [Fact]
    public void Null_techs_and_null_list_items_are_dropped_on_load()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """
            { "Enabled": true, "Technologies": { "Techs": [ null, {
                "Key": "tech_faz_x", "Name": null, "Description": null, "Icon": "tech_x", "Area": null, "Category": null,
                "Ethics": [ null, "ethic_militarist" ], "Prerequisites": [ null ], "Modifiers": [ null, { "Key": null, "Value": 2 }, { "Key": "a", "Value": 1 } ],
                "Perks": [ null, "ap_a" ], "Traditions": [ null ], "Civics": [ null, "civic_a" ], "Origins": [ null, "origin_a" ],
                "Variables": [ null, { "Name": null, "Value": 1 }, { "Name": "a", "Value": 2, "Set": true } ], "VariablesText": null }, null ] } }
            """);

        var tech = Assert.Single(AddonSettingsStore.Load(file).Technologies!.Techs!);

        Assert.Equal(("tech_faz_x", "", "", "", ""), (tech.Key, tech.Name, tech.Description, tech.Area, tech.Category));
        Assert.Equal(["ethic_militarist"], tech.Ethics!);
        Assert.Null(tech.Prerequisites);
        Assert.Equal([new TechModifier("", 2), new TechModifier("a", 1)], tech.Modifiers!);
        Assert.Equal(("ap_a", "civic_a", "origin_a"), (Assert.Single(tech.Perks!), Assert.Single(tech.Civics!), Assert.Single(tech.Origins!)));
        Assert.Null(tech.Traditions);
        Assert.Equal([new TechVariable("", 1), new TechVariable("a", 2, Set: true)], tech.Variables!);
        Assert.Equal("", tech.VariablesText);
    }

    [Fact]
    public void An_empty_tech_list_loads_as_none()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """{ "Technologies": { "Enabled": false, "Techs": [ null ] } }""");

        var t = AddonSettingsStore.Load(file).Technologies!;

        Assert.False(t.Enabled);
        Assert.Null(t.Techs);
    }

    [Fact]
    public void Techs_compare_by_value_including_their_lists()
    {
        var copy = WithTechs() with
        {
            Technologies = new TechnologiesSettings(Techs: WithTechs().Technologies!.Techs!.Select(t => t with
            {
                Ethics = t.Ethics?.ToList(), Prerequisites = t.Prerequisites?.ToArray(), Modifiers = t.Modifiers?.ToList(),
                Perks = t.Perks?.ToList(), Traditions = t.Traditions?.ToArray(), Civics = t.Civics?.ToList(), Origins = t.Origins?.ToArray(),
                Variables = t.Variables?.ToList(),
            }).ToList()),
        };
        var tech = PatronageTech();

        Assert.Equal(WithTechs(), copy);
        Assert.Equal(WithTechs().GetHashCode(), copy.GetHashCode());
        Assert.Equal(tech.GetHashCode(), (tech with { Ethics = ["ethic_authoritarian"] }).GetHashCode());
        Assert.NotEqual(tech, tech with { Modifiers = [.. tech.Modifiers!.Reverse()] });
        Assert.NotEqual(tech, tech with { Modifiers = [new TechModifier("divided_patrongage_max_subjects", 2), tech.Modifiers![1]] });
        Assert.NotEqual(tech, tech with { Prerequisites = null });
        Assert.NotEqual(tech, tech with { Cost = 1 });
        CustomTech[] changed =
        [
            tech with { Perks = ["ap_b", "ap_a"] }, tech with { Traditions = null }, tech with { Civics = ["civic_b"] }, tech with { Origins = null },
            tech with { Variables = [new TechVariable("ring_limit", 1.5), new TechVariable("ring_mode", 2)] }, tech with { VariablesText = "" },
        ];
        Assert.All(changed, t => Assert.NotEqual(tech, t));
        Assert.Equal(tech with { Perks = null, Variables = null }, tech with { Perks = [], Variables = [] });
        Assert.Equal(tech with { Ethics = [] }, tech with { Ethics = null });
        Assert.Equal(new TechnologiesSettings(Techs: []), new TechnologiesSettings());
        Assert.NotEqual(WithTechs(), WithTechs() with { Technologies = WithTechs().Technologies! with { Enabled = false } });
    }

    [Fact]
    public void Normalize_keeps_the_techs()
    {
        using var game = Game();

        var n = WithTechs().Normalize(game.Catalog());

        Assert.Equal(WithTechs(), n);
        Assert.Equal(WithTechs().Technologies, (WithTechs() with { Marketplace = new MarketplaceSettings(MaxBaseAmounts: 200) }).Normalize(game.Catalog()).Technologies);
    }

    static MarketFixture Game() => new MarketFixture()
        .Base("common/strategic_resources/00_strategic_resources.txt", """
            energy = { tradable = yes category = basic market_amount = 100 market_price = 100 max = 25000 }
            influence = { category = other max = 1000 fixed_max_amount = yes }
            nuclei_soup = { tradable = yes category = strategic }
            """)
        .Base("common/defines/00_defines.txt", """
            NEconomy = {
            	MARKET_TRADE_FEE_BASE = 0.3
            	MARKET_TRADE_FEE_MIN = 0.05
            	MARKET_MIN_FLUCTUATION_FROM_BASE_PRICE = -80
            	MARKET_MAX_FLUCTUATION_FROM_BASE_PRICE = 400
            	MARKET_MAX_BASE_AMOUNTS = 200
            }
            NAI = { AI_ALLOWED_TO_BUY = { "energy" } AI_ALLOWED_TO_SELL = { "energy" } }
            """);

    [Fact]
    public void Normalize_drops_overrides_equal_to_the_game_values()
    {
        using var game = Game();
        var catalog = game.Catalog();
        var s = new AddonSettings(Enabled: true, new MarketplaceSettings(
            MaxBaseAmounts: 200, TradeFeeBase: 0.30000001, TradeFeeMin: 0.1, MinFluctuation: -80, MaxFluctuation: 500,
            Resources: new Dictionary<string, ResourceOverride>
            {
                ["energy"] = new(OnMarket: true, MarketAmount: 100, MarketPrice: 150, Tradable: true, AiTrades: true, BaseStorage: 25000),
                ["influence"] = new(BaseStorage: 5000),
                ["nuclei_soup"] = new(OnMarket: false, MarketAmount: 7, BaseStorage: 100, AiTrades: false),
                ["mystery"] = new(Tradable: true),
            }));

        var n = s.Normalize(catalog);

        var m = n.Marketplace!;
        Assert.True(n.Enabled);
        Assert.Null(m.MaxBaseAmounts);
        Assert.Null(m.TradeFeeBase);
        Assert.Equal(0.1, m.TradeFeeMin);
        Assert.Null(m.MinFluctuation);
        Assert.Equal(500, m.MaxFluctuation);
        Assert.Equal(["energy", "mystery"], m.Resources!.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new ResourceOverride(MarketPrice: 150), m.Resources["energy"]);
        Assert.Equal(new ResourceOverride(Tradable: true), m.Resources["mystery"]);
        Assert.Equal(4, m.ChangeCount);
    }

    [Fact]
    public void Normalize_keeps_real_changes()
    {
        using var game = Game();
        var catalog = game.Catalog();
        var s = new AddonSettings(Enabled: true, new MarketplaceSettings(
            Resources: new Dictionary<string, ResourceOverride>
            {
                ["energy"] = new(OnMarket: false, MarketPrice: 150, AiTrades: false, BaseStorage: 30000),
                ["nuclei_soup"] = new(OnMarket: true, MarketAmount: 10, MarketPrice: 100, AiTrades: true, Tradable: false),
            }));

        var m = s.Normalize(catalog).Marketplace!;

        // Off the market, a price has no effect.
        Assert.Equal(new ResourceOverride(OnMarket: false, AiTrades: false, BaseStorage: 30000), m.Resources!["energy"]);
        Assert.Equal(new ResourceOverride(OnMarket: true, MarketAmount: 10, MarketPrice: 100, AiTrades: true, Tradable: false), m.Resources["nuclei_soup"]);
        Assert.Equal(8, m.ChangeCount);
    }

    [Fact]
    public void Normalize_with_nothing_left_has_no_resources()
    {
        using var game = Game();
        var s = new AddonSettings(Enabled: true, new MarketplaceSettings(Enabled: false,
            Resources: new Dictionary<string, ResourceOverride> { ["energy"] = new(Tradable: true), ["food"] = new() }));

        var m = s.Normalize(game.Catalog()).Marketplace!;

        Assert.False(m.Enabled);
        Assert.Null(m.Resources);
        Assert.Equal(0, m.ChangeCount);
        Assert.Equal(new AddonSettings(), new AddonSettings().Normalize(game.Catalog()));
    }

    static SubjectType MiningType() => new("preset_faz_mining", "Mining Concession", "Mines for the overlord.", "It digs.",
        "GFX_diplomacy_status_is_tributary", "preset_tributary",
        Terms: new Dictionary<string, string> { ["subject_expand"] = "subject_can_expand", ["joins_overlord_wars"] = "joins_overlord_wars_none" },
        Contribution: [new GroupRange("resource_subsidies_basic", 0.3, 0.75, 0.3), new GroupRange("resource_subsidies_faz_rare", 0, 0.5)],
        RequirementsFrom: "preset_tributary", AiProposes: false, OverlordWeight: 90);

    static AddonSettings WithVassalTerms() => new(Enabled: true, VassalTerms: new VassalTermsSettings(
        Types: [MiningType()],
        BaseTypeEdits: [new TypeEdit("preset_vassal", [new GroupRange("resource_subsidies_basic", -0.3, 0.6, 0.1)])],
        Groups: [new ResourceGroup("resource_subsidies_faz_rare", "Rare", ["sr_dark_matter", "sr_zro"], Weight: 2, BaseMax: 0.25, ShownFor: ["preset_faz_mining"])],
        BaseGroupEdits: [new GroupEdit("resource_subsidies_basic", ["energy", "minerals"]), new GroupEdit("resource_subsidies_advanced", Weight: 0.75)]));

    [Fact]
    public void Vassal_terms_round_trip()
    {
        using var tmp = new TempDir();
        var file = Path.Combine(tmp.Path, "addons.json");

        AddonSettingsStore.Save(file, WithVassalTerms());
        var back = AddonSettingsStore.Load(file);

        Assert.Equal(WithVassalTerms(), back);
        var vassal = back.VassalTerms!;
        Assert.True(vassal.Enabled);
        var type = Assert.Single(vassal.Types!);
        Assert.Equal("joins_overlord_wars_none", type.Terms!["joins_overlord_wars"]);
        Assert.Equal(new GroupRange("resource_subsidies_faz_rare", 0, 0.5), type.Contribution![1]);
        Assert.Equal((false, true, 90, 50), (type.AiProposes, type.PlayersCanPick, type.OverlordWeight, type.SubjectWeight));
        Assert.Equal(0.1, vassal.BaseTypeEdits![0].Contribution[0].Default);
        Assert.Equal((2.0, 0.0, 0.25), (vassal.Groups![0].Weight, vassal.Groups[0].BaseMin, vassal.Groups[0].BaseMax));
        Assert.Null(vassal.BaseGroupEdits![1].Resources);
        Assert.Equal(0.75, vassal.BaseGroupEdits[1].Weight);
        Assert.Null(back.Technologies);
    }

    [Fact]
    public void Missing_vassal_fields_take_the_defaults()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """
            { "VassalTerms": {
                "Types": [ { "Key": "preset_faz_x", "Name": "X", "Description": "", "Flavor": "", "Icon": "GFX_x", "CopiedFrom": "preset_vassal" } ],
                "Groups": [ { "Key": "resource_subsidies_faz_x", "Name": "X", "Resources": [ "nanites" ] } ],
                "BaseTypeEdits": [ { "Type": "preset_vassal", "Contribution": [ { "Group": "resource_subsidies_basic", "Min": -0.5, "Max": 0.5 } ] } ],
                "BaseGroupEdits": [ { "Group": "resource_subsidies_basic" } ] } }
            """);

        var v = AddonSettingsStore.Load(file).VassalTerms!;

        Assert.True(v.Enabled);
        Assert.Equal(new SubjectType("preset_faz_x", "X", "", "", "GFX_x", "preset_vassal"), Assert.Single(v.Types!));
        Assert.Equal(("", true, true, 50, 50), (v.Types![0].RequirementsFrom, v.Types[0].PlayersCanPick, v.Types[0].AiProposes, v.Types[0].OverlordWeight, v.Types[0].SubjectWeight));
        Assert.Equal(new ResourceGroup("resource_subsidies_faz_x", "X", ["nanites"]), Assert.Single(v.Groups!));
        Assert.Equal((1.0, 0.0, 0.0), (v.Groups![0].Weight, v.Groups[0].BaseMin, v.Groups[0].BaseMax));
        Assert.Equal(0, Assert.Single(v.BaseTypeEdits!).Contribution[0].Default);
        Assert.Equal(new GroupEdit("resource_subsidies_basic"), Assert.Single(v.BaseGroupEdits!));
    }

    [Fact]
    public void Null_vassal_items_are_dropped_on_load()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """
            { "Enabled": true, "VassalTerms": {
                "Types": [ null, { "Key": null, "Name": null, "Description": null, "Flavor": null, "Icon": null, "CopiedFrom": null, "RequirementsFrom": null,
                    "Terms": { "subject_expand": null, "joins_subject_wars": "joins_subject_wars_none" },
                    "Contribution": [ null, { "Group": null, "Min": 0, "Max": 0.5 } ] } ],
                "BaseTypeEdits": [ null, { "Type": null, "Contribution": null } ],
                "Groups": [ null, { "Key": "resource_subsidies_faz_x", "Name": null, "Resources": null, "ShownFor": [ null ] },
                    { "Key": "resource_subsidies_faz_y", "Name": "Y", "Resources": [ null, "nanites" ], "ShownFor": [ null, "preset_vassal" ] } ],
                "BaseGroupEdits": [ null, { "Group": null, "Resources": [ null ] }, { "Group": "resource_subsidies_basic", "Resources": null } ] } }
            """);

        var v = AddonSettingsStore.Load(file).VassalTerms!;

        var type = Assert.Single(v.Types!);
        Assert.Equal(("", "", "", "", "", "", ""), (type.Key, type.Name, type.Description, type.Flavor, type.Icon, type.CopiedFrom, type.RequirementsFrom));
        Assert.Equal(["joins_subject_wars"], type.Terms!.Keys);
        Assert.Equal([new GroupRange("", 0, 0.5)], type.Contribution!);
        var edit = Assert.Single(v.BaseTypeEdits!);
        Assert.Equal("", edit.Type);
        Assert.Empty(edit.Contribution);
        Assert.Equal(2, v.Groups!.Count);
        Assert.Equal(("", 0, (IReadOnlyList<string>?)null), (v.Groups[0].Name, v.Groups[0].Resources.Count, v.Groups[0].ShownFor));
        Assert.Equal(["nanites"], v.Groups[1].Resources);
        Assert.Equal(["preset_vassal"], v.Groups[1].ShownFor!);
        // An empty resource list stays empty (the group loses its resources), a missing one stays null (the resources don't change).
        Assert.Equal(new GroupEdit("", []), v.BaseGroupEdits![0]);
        Assert.Empty(v.BaseGroupEdits[0].Resources!);
        Assert.Null(v.BaseGroupEdits[1].Resources);
    }

    [Fact]
    public void Empty_vassal_lists_load_as_none()
    {
        using var tmp = new TempDir();
        var file = tmp.Write("addons.json", """{ "VassalTerms": { "Enabled": false, "Types": [ null ], "BaseTypeEdits": [], "Groups": [ null ], "BaseGroupEdits": [ null ] } }""");

        var v = AddonSettingsStore.Load(file).VassalTerms!;

        Assert.False(v.Enabled);
        Assert.Equal((null, null, null, null), (v.Types, v.BaseTypeEdits, v.Groups, v.BaseGroupEdits));
    }

    [Fact]
    public void Vassal_terms_compare_by_value_including_their_lists_and_terms()
    {
        var original = WithVassalTerms().VassalTerms!;
        var copy = original with
        {
            Types = original.Types!.Select(t => t with
            {
                Terms = new Dictionary<string, string>(t.Terms!.Reverse()), Contribution = t.Contribution!.ToArray(),
            }).ToList(),
            BaseTypeEdits = original.BaseTypeEdits!.Select(e => e with { Contribution = e.Contribution.ToList() }).ToArray(),
            Groups = original.Groups!.Select(g => g with { Resources = g.Resources.ToArray(), ShownFor = g.ShownFor!.ToList() }).ToList(),
            BaseGroupEdits = original.BaseGroupEdits!.Select(e => e with { Resources = e.Resources?.ToArray() }).ToList(),
        };
        var type = MiningType();

        Assert.Equal(original, copy);
        Assert.Equal(original.GetHashCode(), copy.GetHashCode());
        Assert.Equal(WithVassalTerms(), WithVassalTerms() with { VassalTerms = copy });
        Assert.Equal(type.GetHashCode(), (type with { Contribution = type.Contribution!.ToList() }).GetHashCode());
        Assert.NotEqual(type, type with { Terms = new Dictionary<string, string> { ["subject_expand"] = "subject_cannot_expand", ["joins_overlord_wars"] = "joins_overlord_wars_none" } });
        Assert.NotEqual(type, type with { Terms = new Dictionary<string, string> { ["subject_expand"] = "subject_can_expand" } });
        Assert.NotEqual(type, type with { Contribution = [.. type.Contribution!.Reverse()] });
        Assert.NotEqual(type, type with { PlayersCanPick = false });
        Assert.Equal(type with { Terms = new Dictionary<string, string>(), Contribution = [] }, type with { Terms = null, Contribution = null });
        Assert.NotEqual(original, original with { Groups = [original.Groups![0] with { Resources = ["sr_zro", "sr_dark_matter"] }] });
        Assert.NotEqual(original, original with { Groups = [original.Groups![0] with { ShownFor = null }] });
        Assert.NotEqual(original, original with { BaseTypeEdits = [new TypeEdit("preset_vassal", [new GroupRange("resource_subsidies_basic", -0.3, 0.6)])] });
        Assert.NotEqual(original, original with { Enabled = false });
        Assert.Equal(new VassalTermsSettings(Types: [], BaseTypeEdits: [], Groups: [], BaseGroupEdits: []), new VassalTermsSettings());
    }

    [Fact]
    public void A_group_edit_that_empties_the_resources_differs_from_one_that_keeps_them()
    {
        Assert.NotEqual(new GroupEdit("resource_subsidies_basic"), new GroupEdit("resource_subsidies_basic", []));
        Assert.Equal(new GroupEdit("resource_subsidies_basic", []), new GroupEdit("resource_subsidies_basic", new List<string>()));
        Assert.NotEqual(new GroupEdit("resource_subsidies_basic", Weight: 1), new GroupEdit("resource_subsidies_basic"));
        Assert.Equal(new GroupEdit("resource_subsidies_basic", ["food"], 2), new GroupEdit("resource_subsidies_basic", new[] { "food" }, 2));
    }

    [Fact]
    public void Normalize_keeps_the_vassal_terms()
    {
        using var game = Game();

        Assert.Equal(WithVassalTerms(), WithVassalTerms().Normalize(game.Catalog()));
    }
}
