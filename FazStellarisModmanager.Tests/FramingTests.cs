using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Session;
using FazStellarisModmanager.Core.Snapshots;

namespace FazStellarisModmanager.Tests;

public class FramingTests
{
    static async Task<SessionMessage?> RoundTrip(SessionMessage m)
    {
        var ms = new MemoryStream();
        await Framing.WriteAsync(ms, m);
        ms.Position = 0;
        return await Framing.ReadAsync(ms);
    }

    static byte[] FrameOf(byte[] body)
    {
        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
        body.CopyTo(frame, 4);
        return frame;
    }

    static byte[] Gzip(string text)
    {
        var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true)) gz.Write(Encoding.UTF8.GetBytes(text));
        return ms.ToArray();
    }

    [Fact]
    public async Task Round_trips_messages()
    {
        Assert.Equal(new Hello(1, "1.0", "Faz"), await RoundTrip(new Hello(1, "1.0", "Faz")));
        var roster = (Roster)(await RoundTrip(new Roster([new PlayerInfo("a", "Alice", false, PlayerStatus.Mismatch, new DiffSummary(true, 0, 0, 2, 0, 1, 0), null)])))!;
        var p = Assert.Single(roster.Players);
        Assert.Equal(("Alice", PlayerStatus.Mismatch, 2), (p.Name, p.Status, p.Summary!.Missing));
        Assert.IsType<Bye>(await RoundTrip(new Bye(null)));
        Assert.Equal(new StreamingState(false, true), await RoundTrip(new StreamingState(false, true)));
    }

    [Fact]
    public async Task Measured_encoding_reads_back_and_reports_the_json_size()
    {
        SessionMessage message = new Bye("Host closed the session.");

        var (frame, jsonBytes) = Framing.EncodeMeasured(message);

        Assert.Equal(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(message, Framing.Json).Length, jsonBytes);
        Assert.Equal(message, await Framing.ReadAsync(new MemoryStream(frame)));
    }

    [Fact]
    public async Task Round_trips_a_large_snapshot()
    {
        var files = Enumerable.Range(0, 50_000).Select(i => new ModFile($"common/file_{i}.txt", i.ToString("x32"), i)).ToList();
        var snap = new MachineSnapshot("PC", "v4.4", "C:/game", DateTime.UtcNow,
            new ModSnapshot("base", "Stellaris", "", null, null, null, "", 0, files), [], [], ["w"]);
        var list = new ModList("L", [new ModListEntry("ugc:1", "A", "mod/ugc_1.mod", "1")], []);

        var back = (Welcome)(await RoundTrip(new Welcome("id", list, snap, null)))!;

        Assert.Equal(50_000, back.HostSnapshot.Base.Files.Count);
        Assert.Equal(files[123], back.HostSnapshot.Base.Files[123]);
        Assert.Equal("ugc:1", back.HostList.Mods.Single().Key);
        Assert.Equal(new[] { "w" }, back.HostSnapshot.Warnings);
        Assert.Null(back.Addons);
    }

    [Fact]
    public async Task Round_trips_the_hosts_addon_settings()
    {
        var snap = new MachineSnapshot("PC", "v4.4", "C:/game", DateTime.UtcNow, new ModSnapshot("base", "Stellaris", "", null, null, null, "", 0, []), [], []);
        var list = new ModList("L", [], []);
        var addons = new AddonSettings(true, new MarketplaceSettings(MaxBaseAmounts: 1000, TradeFeeBase: 0.25, MinFluctuation: -50,
            Resources: new Dictionary<string, ResourceOverride> { ["nanites"] = new(OnMarket: true, MarketPrice: 40, AiTrades: true), ["energy"] = new(BaseStorage: 30000) }));

        var welcome = (Welcome)(await RoundTrip(new Welcome("id", list, snap, addons)))!;
        var target = (HostTargetUpdate)(await RoundTrip(new HostTargetUpdate(list, snap, addons)))!;

        Assert.Equal(addons, welcome.Addons);
        Assert.Equal(addons, target.Addons);
        Assert.Null(((HostTargetUpdate)(await RoundTrip(new HostTargetUpdate(list, snap, null)))!).Addons);
    }

    [Fact]
    public async Task Round_trips_the_hosts_custom_techs()
    {
        var snap = new MachineSnapshot("PC", "v4.5", "C:/game", DateTime.UtcNow, new ModSnapshot("base", "Stellaris", "", null, null, null, "", 0, []), [], []);
        var list = new ModList("L", [], []);
        var addons = new AddonSettings(true, Technologies: new TechnologiesSettings(Techs:
        [
            new CustomTech("tech_faz_imperial_patronage", "Imperial Patronage Doctrine", "Our administrators learn to keep more subjects content.",
                "repeatable_diplomacy_tech", Ethics: ["ethic_authoritarian"], Prerequisites: ["tech_galactic_administration"],
                Modifiers: [new TechModifier("divided_patrongage_max_subjects", 1), new TechModifier("country_unity_produces_mult", -0.125)]),
            new CustomTech("tech_faz_lasers", "Lasers", "", "tech_lasers_1", Area: "physics", Category: "particles", Tier: 2,
                Repeatable: false, Rare: true, Cost: 3000, CostPerLevel: 0, Weight: 50),
        ]));

        var welcome = (Welcome)(await RoundTrip(new Welcome("id", list, snap, addons)))!;
        var target = (HostTargetUpdate)(await RoundTrip(new HostTargetUpdate(list, snap, addons)))!;

        Assert.Equal(addons, welcome.Addons);
        Assert.Equal(addons, target.Addons);
        Assert.Equal(-0.125, welcome.Addons!.Technologies!.Techs![0].Modifiers![1].Value);
        Assert.True(welcome.Addons.Technologies.Techs[1].Rare);
    }

    [Fact]
    public async Task Round_trips_the_hosts_vassal_terms()
    {
        var snap = new MachineSnapshot("PC", "v4.5", "C:/game", DateTime.UtcNow, new ModSnapshot("base", "Stellaris", "", null, null, null, "", 0, []), [], []);
        var list = new ModList("L", [], []);
        var addons = new AddonSettings(true, VassalTerms: new VassalTermsSettings(
            Types:
            [
                new SubjectType("preset_faz_mining_concession", "Mining Concession", "Mines for the overlord.", "Ore flows upward.",
                    "GFX_diplomacy_status_is_satrapy", "preset_tributary",
                    Terms: new Dictionary<string, string> { ["subject_expand"] = "subject_can_expand_with_tithe", ["joins_overlord_wars"] = "joins_overlord_wars_none" },
                    Contribution: [new GroupRange("resource_subsidies_basic", 0.15, 0.6, 0.3), new GroupRange("resource_subsidies_faz_rare", -0.25, 0.5)],
                    RequirementsFrom: "preset_tributary", PlayersCanPick: false, AiProposes: false, OverlordWeight: 60, SubjectWeight: 40),
            ],
            BaseTypeEdits: [new TypeEdit("preset_vassal", [new GroupRange("resource_subsidies_basic", -0.3, 0.6, 0.1)])],
            Groups: [new ResourceGroup("resource_subsidies_faz_rare", "Rare", ["sr_zro", "nanites"], Weight: 2, BaseMin: -0.1, BaseMax: 0.25,
                ShownFor: ["preset_faz_mining_concession", "preset_vassal"])],
            BaseGroupEdits: [new GroupEdit("resource_subsidies_strategic", Weight: 1.25), new GroupEdit("resource_subsidies_advanced", [])]));

        var welcome = (Welcome)(await RoundTrip(new Welcome("id", list, snap, addons)))!;
        var target = (HostTargetUpdate)(await RoundTrip(new HostTargetUpdate(list, snap, addons)))!;

        Assert.Equal(addons, welcome.Addons);
        Assert.Equal(addons, target.Addons);
        var vassal = welcome.Addons!.VassalTerms!;
        Assert.Equal("subject_can_expand_with_tithe", vassal.Types![0].Terms!["subject_expand"]);
        Assert.Equal(-0.25, vassal.Types[0].Contribution![1].Min);
        Assert.Null(vassal.BaseGroupEdits![0].Resources);
        Assert.Empty(vassal.BaseGroupEdits[1].Resources!);
    }

    [Fact]
    public async Task Round_trips_subject_type_bonuses_levels_blocked_values_switch_and_perk_names_and_the_level_ranges_of_a_game_specialist()
    {
        var snap = new MachineSnapshot("PC", "v4.6", "C:/game", DateTime.UtcNow, new ModSnapshot("base", "Stellaris", "", null, null, null, "", 0, []), [], []);
        var list = new ModList("L", [], []);
        var addons = new AddonSettings(true, VassalTerms: new VassalTermsSettings(
            Types:
            [
                new SubjectType("preset_faz_mining_concession", "Mining Concession", "Mines for the overlord.", "Ore flows upward.",
                    "GFX_diplomacy_status_is_satrapy", "preset_tributary",
                    Contribution: [new GroupRange("resource_subsidies_basic", 0.15, 0.6, 0.3)],
                    SubjectBonuses: [new Bonus("country_minerals_produces_mult", 0.1), new Bonus("diplo_weight_mult", -0.25)],
                    OverlordBonuses: [new Bonus("country_minerals_produces_mult", 0.03), new Bonus("starbase_upgrade_cost_mult", -0.1, Once: true)],
                    Levels: new SubjectLevels("prospectorium", "ethic_materialist", "ethic_spiritualist",
                    [
                        new SubjectLevel(Subject: [new Bonus("country_minerals_produces_mult", 0.1)], Overlord: [new Bonus("country_minerals_produces_mult", 0.02)],
                            SubjectPerk: "Deep Shafts", OverlordPerk: "Ore Tithe"),
                        new SubjectLevel(10, Contribution: [new GroupRange("resource_subsidies_basic", 0.3, 0.75)]),
                        new SubjectLevel(30.5, [new Bonus("country_alloys_produces_mult", 0.05)]),
                    ]),
                    Blocked: ["joins_subject_wars_none", "subject_can_be_integrated"],
                    FullDiplomaticWeight: true),
            ],
            BaseTypeEdits:
            [
                new TypeEdit("preset_bulwark", [new GroupRange("resource_subsidies_basic", -0.75, -0.3, -0.3)],
                [
                    new LevelRanges(2, [new GroupRange("resource_subsidies_basic", -0.75, -0.45)]),
                    new LevelRanges(3, [new GroupRange("resource_subsidies_advanced", -0.75, 0)]),
                ]),
            ]));

        var welcome = (Welcome)(await RoundTrip(new Welcome("id", list, snap, addons)))!;
        var target = (HostTargetUpdate)(await RoundTrip(new HostTargetUpdate(list, snap, addons)))!;

        Assert.Equal(addons, welcome.Addons);
        Assert.Equal(addons, target.Addons);
        var vassal = welcome.Addons!.VassalTerms!;
        var type = vassal.Types![0];
        Assert.True(type.OverlordBonuses![1].Once);
        Assert.Equal(-0.25, type.SubjectBonuses![1].Value);
        Assert.Equal("ethic_spiritualist", type.Levels!.DislikedEthic);
        Assert.Equal(30.5, type.Levels.Steps![2].Years);
        Assert.Equal(0.75, type.Levels.Steps[1].Contribution![0].Max);
        Assert.Equal(("Deep Shafts", "Ore Tithe"), (type.Levels.Steps[0].SubjectPerk, type.Levels.Steps[0].OverlordPerk));
        Assert.Equal(["joins_subject_wars_none", "subject_can_be_integrated"], type.Blocked!);
        Assert.True(type.FullDiplomaticWeight);
        Assert.Equal(3, vassal.BaseTypeEdits![0].Levels![1].Level);
        Assert.Equal(-0.45, vassal.BaseTypeEdits[0].Levels![0].Contribution[0].Max);
    }

    [Fact]
    public async Task Header_is_little_endian_length_of_a_gzip_body()
    {
        var ms = new MemoryStream();
        await Framing.WriteAsync(ms, new Bye("x"));
        var bytes = ms.ToArray();

        Assert.Equal(bytes.Length - 4, BinaryPrimitives.ReadInt32LittleEndian(bytes));
        Assert.Equal(new byte[] { 0x1f, 0x8b }, bytes[4..6]);
    }

    [Fact]
    public async Task Clean_end_of_stream_reads_as_null() =>
        Assert.Null(await Framing.ReadAsync(new MemoryStream()));

    [Fact]
    public async Task Truncated_frames_throw_end_of_stream()
    {
        var ms = new MemoryStream();
        await Framing.WriteAsync(ms, new Bye("x"));
        var bytes = ms.ToArray();

        await Assert.ThrowsAsync<EndOfStreamException>(() => Framing.ReadAsync(new MemoryStream(bytes[..^3])));
        await Assert.ThrowsAsync<EndOfStreamException>(() => Framing.ReadAsync(new MemoryStream(bytes[..2])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(Framing.MaxFrameBytes + 1)]
    public async Task Bad_lengths_throw_invalid_data(int length)
    {
        var header = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header, length);

        await Assert.ThrowsAsync<InvalidDataException>(() => Framing.ReadAsync(new MemoryStream(header)));
    }

    [Fact]
    public async Task Garbage_body_throws_invalid_data() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Framing.ReadAsync(new MemoryStream(FrameOf([1, 2, 3]))));

    [Fact]
    public async Task Unknown_message_type_throws_invalid_data() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Framing.ReadAsync(new MemoryStream(FrameOf(Gzip("{\"type\":\"nope\"}")))));

    [Fact]
    public async Task Malformed_json_throws_invalid_data() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Framing.ReadAsync(new MemoryStream(FrameOf(Gzip("{not json")))));

    [Fact]
    public async Task Frames_above_the_per_call_cap_throw_invalid_data()
    {
        var ms = new MemoryStream();
        await Framing.WriteAsync(ms, new Bye("x"));
        ms.Position = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => Framing.ReadAsync(ms, maxFrameBytes: 4));
    }

    [Theory]
    [InlineData("{\"type\":\"hello\"}")]
    [InlineData("{\"type\":\"welcome\"}")]
    public async Task Incomplete_messages_throw_invalid_data(string json) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Framing.ReadAsync(new MemoryStream(FrameOf(Gzip(json)))));
}
