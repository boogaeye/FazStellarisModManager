using FazStellarisModmanager.Core.Diff;
using FazStellarisModmanager.Core.Saves;
using FazStellarisModmanager.Core.Session;
using FazStellarisModmanager.Tests.TestUtil;

namespace FazStellarisModmanager.Tests;

public class SessionProtocolTests
{
    [Theory]
    [InlineData("1.2.3.4", "1.2.3.4", SessionProtocol.DefaultPort)]
    [InlineData(" myhost:1234 ", "myhost", 1234)]
    [InlineData("10.0.0.5:27015", "10.0.0.5", 27015)]
    [InlineData("::1", "::1", 27015)]
    [InlineData("[::1]", "::1", 27015)]
    [InlineData("[::1]:5000", "::1", 5000)]
    public void Parses_addresses(string input, string host, int port) =>
        Assert.Equal((host, port), SessionProtocol.ParseAddress(input));

    [Theory]
    [InlineData("1.2.3.4", 27015, "1.2.3.4:27015")]
    [InlineData(" myhost ", 5000, "myhost:5000")]
    [InlineData("::1", 5000, "[::1]:5000")]
    public void Formats_addresses_that_parse_back(string host, int port, string expected)
    {
        Assert.Equal(expected, SessionProtocol.FormatAddress(host, port));
        Assert.Equal((host.Trim(), port), SessionProtocol.ParseAddress(expected));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(":80")]
    [InlineData("host:0")]
    [InlineData("host:70000")]
    [InlineData("host:abc")]
    [InlineData("host:")]
    [InlineData("http://x")]
    [InlineData("host:+80")]
    [InlineData("[::1")]
    public void Rejects_bad_addresses(string input) =>
        Assert.Throws<ArgumentException>(() => SessionProtocol.ParseAddress(input));

    [Fact]
    public void Status_reflects_match_mismatch_and_reliability()
    {
        var host = TestSnapshots.Machine("H", "ugc:1", "ugc:2");

        Assert.Equal(PlayerStatus.Ready, SessionProtocol.StatusFor(ModDiffer.Diff(host, TestSnapshots.Machine("A", "ugc:1", "ugc:2"))));
        Assert.Equal(PlayerStatus.Mismatch, SessionProtocol.StatusFor(ModDiffer.Diff(host, TestSnapshots.Machine("B", "ugc:1"))));
        var withWarnings = TestSnapshots.Machine("C", "ugc:1", "ugc:2") with { Warnings = ["  [unreadable] x"] };
        Assert.Equal(PlayerStatus.Unreliable, SessionProtocol.StatusFor(ModDiffer.Diff(host, withWarnings)));
    }

    [Fact]
    public void Missing_mod_with_warnings_is_a_mismatch()
    {
        var host = TestSnapshots.Machine("H", "ugc:1", "ugc:2");
        var mine = TestSnapshots.Machine("C", "ugc:1") with { Warnings = ["  [unreadable] x"] };

        Assert.Equal(PlayerStatus.Mismatch, SessionProtocol.StatusFor(ModDiffer.Diff(host, mine)));
    }

    [Fact]
    public void Protocol_is_version_10() => Assert.Equal(10, SessionProtocol.Version);

    [Theory]
    [InlineData(false, false, StreamMode.Off, false, false)]
    [InlineData(false, true, StreamMode.Technology, false, true)]
    [InlineData(true, false, StreamMode.LiveGame, true, true)]
    [InlineData(true, true, StreamMode.LiveGame, true, true)]
    public void Live_game_wins_and_includes_the_techs(bool liveGame, bool technology, StreamMode mode, bool stateLive, bool stateTech)
    {
        Assert.Equal(mode, StreamModes.For(liveGame, technology));
        Assert.Equal(mode, StreamModes.For(new FazStellarisModmanager.Core.AppSettings(StreamLiveGame: liveGame, StreamTechnology: technology)));
        Assert.Equal(new StreamingState(stateLive, stateTech), StreamModes.StateFor(mode, ResourceSharing.Off));
    }

    [Theory]
    [InlineData(StreamMode.LiveGame, ResourceSharing.Own, true, true, true, false)]
    [InlineData(StreamMode.LiveGame, ResourceSharing.Everyone, true, true, true, true)]
    [InlineData(StreamMode.LiveGame, ResourceSharing.Off, true, true, false, false)]
    [InlineData(StreamMode.Technology, ResourceSharing.Everyone, false, true, false, false)]
    [InlineData(StreamMode.Off, ResourceSharing.Own, false, false, false, false)]
    public void Resources_are_shared_only_with_the_live_game(StreamMode mode, ResourceSharing sharing, bool live, bool tech, bool resources, bool everyone) =>
        Assert.Equal(new StreamingState(live, tech, resources, everyone), StreamModes.StateFor(mode, sharing));

    [Theory]
    [InlineData(false, false, ResourceSharing.Off)]
    [InlineData(false, true, ResourceSharing.Off)]
    [InlineData(true, false, ResourceSharing.Own)]
    [InlineData(true, true, ResourceSharing.Everyone)]
    public void Sharing_follows_the_two_switches(bool resources, bool everyone, ResourceSharing expected)
    {
        Assert.Equal(expected, StreamModes.SharingFor(resources, everyone));
        Assert.Equal(expected, StreamModes.SharingFor(new FazStellarisModmanager.Core.AppSettings(StreamResources: resources, StreamResourcesEveryone: everyone)));
        Assert.Equal(ResourceSharing.Own, StreamModes.SharingFor(new FazStellarisModmanager.Core.AppSettings()));
    }

    [Fact]
    public void Summary_counts_and_describes_differences()
    {
        var host = TestSnapshots.Machine("H", "ugc:1", "ugc:2", "ugc:3");
        var mine = TestSnapshots.Machine("M", "ugc:3", "ugc:1");

        var s = DiffSummary.From(ModDiffer.Diff(host, mine));

        Assert.Equal((1, 0, 0, 1), (s.Missing, s.Extra, s.Different, s.OutOfOrder));
        Assert.Equal("1 missing, load order differs", s.ToString());
        Assert.Equal("matches", DiffSummary.From(ModDiffer.Diff(host, host)).ToString());
    }
}
