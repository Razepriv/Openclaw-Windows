using FluentAssertions;
using OpenClaw.Core.Remote;

namespace OpenClaw.Windows.Tests.Phase7;

public sealed class TailscaleClientTests
{
    [Fact]
    public void ParseStatusJson_EmptyString_ReturnsFailure()
    {
        var snap = TailscaleClient.ParseStatusJson("");
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("EMPTY");
    }

    [Fact]
    public void ParseStatusJson_BadJson_ReturnsFailure()
    {
        var snap = TailscaleClient.ParseStatusJson("{not json");
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("BAD_JSON");
    }

    [Fact]
    public void ParseStatusJson_NonObjectRoot_ReturnsFailure()
    {
        var snap = TailscaleClient.ParseStatusJson("[]");
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("BAD_JSON");
    }

    [Fact]
    public void ParseStatusJson_RealShape_ParsesSelfAndPeers()
    {
        // Trimmed to the fields the client actually reads; matches the
        // shape produced by `tailscale status --json` on Windows.
        var json = """
{
  "BackendState": "Running",
  "Self": {
    "ID": "self-id",
    "HostName": "windows-box",
    "DNSName": "windows-box.tail1234.ts.net.",
    "Online": true,
    "TailscaleIPs": ["100.64.0.2", "fd7a::2"]
  },
  "Peer": {
    "peer-1": {
      "ID": "peer-1",
      "HostName": "linux-vps",
      "DNSName": "linux-vps.tail1234.ts.net.",
      "OS": "linux",
      "Online": true,
      "TailscaleIPs": ["100.64.0.5"],
      "Tags": ["tag:gateway"]
    },
    "peer-2": {
      "ID": "peer-2",
      "HostName": "phone",
      "DNSName": "phone.tail1234.ts.net.",
      "OS": "iOS",
      "Online": false,
      "TailscaleIPs": ["100.64.0.6"]
    }
  }
}
""";
        var snap = TailscaleClient.ParseStatusJson(json);
        snap.Ok.Should().BeTrue();
        snap.Installed.Should().BeTrue();
        snap.Backend.Should().Be("Running");
        snap.Self.Should().NotBeNull();
        snap.Self!.HostName.Should().Be("windows-box");
        snap.Self.TailscaleIps.Should().BeEquivalentTo(new[] { "100.64.0.2", "fd7a::2" });
        snap.Self.Online.Should().BeTrue();
        snap.Peers.Should().HaveCount(2);
        var vps = snap.Peers.Single(p => p.Id == "peer-1");
        vps.HostName.Should().Be("linux-vps");
        vps.OS.Should().Be("linux");
        vps.PrimaryIp.Should().Be("100.64.0.5");
        vps.Online.Should().BeTrue();
        vps.Tags.Should().BeEquivalentTo(new[] { "tag:gateway" });
        var phone = snap.Peers.Single(p => p.Id == "peer-2");
        phone.Online.Should().BeFalse();
    }

    [Fact]
    public void ParseStatusJson_MissingPeerSection_ReturnsEmptyPeers()
    {
        var json = """{"BackendState": "Running", "Self": {}}""";
        var snap = TailscaleClient.ParseStatusJson(json);
        snap.Ok.Should().BeTrue();
        snap.Peers.Should().BeEmpty();
    }

    [Fact]
    public async Task GetStatusAsync_ResolverReturnsNull_ReturnsNotInstalled()
    {
        var client = new TailscaleClient(
            () => null,
            (_, _, _) => throw new InvalidOperationException("should not be called"));
        var snap = await client.GetStatusAsync();
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("NOT_INSTALLED");
        snap.Installed.Should().BeFalse();
    }

    [Fact]
    public async Task GetStatusAsync_RunnerReturnsNonZero_ReturnsExitCodeFailure()
    {
        var client = new TailscaleClient(
            () => "C:\\fake\\tailscale.exe",
            (_, _, _) => Task.FromResult(new ProcessRunResult
            {
                ExitCode = 2,
                Stdout = string.Empty,
                Stderr = "Logged out",
            }));
        var snap = await client.GetStatusAsync();
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("EXIT_CODE");
        snap.ErrorMessage.Should().Be("Logged out");
    }

    [Fact]
    public async Task GetStatusAsync_RunnerReturnsJson_ParsesSuccessfully()
    {
        var json = """{"BackendState": "Running", "Self": {"HostName":"hb"}, "Peer": {}}""";
        var client = new TailscaleClient(
            () => "C:\\fake\\tailscale.exe",
            (_, args, _) =>
            {
                args.Should().BeEquivalentTo(new[] { "status", "--json" });
                return Task.FromResult(new ProcessRunResult
                {
                    ExitCode = 0,
                    Stdout = json,
                    Stderr = string.Empty,
                });
            });
        var snap = await client.GetStatusAsync();
        snap.Ok.Should().BeTrue();
        snap.Self!.HostName.Should().Be("hb");
    }

    [Fact]
    public async Task GetStatusAsync_RunnerThrows_ReturnsRunnerError()
    {
        var client = new TailscaleClient(
            () => "C:\\fake\\tailscale.exe",
            (_, _, _) => throw new InvalidOperationException("boom"));
        var snap = await client.GetStatusAsync();
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("RUNNER_ERROR");
        snap.ErrorMessage.Should().Be("boom");
    }
}

public sealed class TailscaleStatusSnapshotFactoriesTests
{
    [Fact]
    public void Failure_Factory_PopulatesFields()
    {
        var snap = TailscaleStatusSnapshot.Failure("BAD", "oops");
        snap.Ok.Should().BeFalse();
        snap.Installed.Should().BeFalse();
        snap.ErrorCode.Should().Be("BAD");
        snap.ErrorMessage.Should().Be("oops");
    }

    [Fact]
    public void NotInstalled_Factory_PopulatesFields()
    {
        var snap = TailscaleStatusSnapshot.NotInstalled();
        snap.Ok.Should().BeFalse();
        snap.Installed.Should().BeFalse();
        snap.ErrorCode.Should().Be("NOT_INSTALLED");
    }
}
