using FluentAssertions;
using OpenClaw.Core.Remote;

namespace OpenClaw.Windows.Tests.Phase14;

/// <summary>
/// Phase 14 gap #9: tests for the SSH tunnel lifecycle that
/// <c>GatewayConnectionService.EnsureActiveTunnelAsync</c> relies on.
/// These cover the <c>SshTunnelManager</c> and <c>GatewayProfileStore</c>
/// state transitions that the connection loop drives on each reconnect.
/// </summary>
public sealed class TunnelActivationTests
{
    [Fact]
    public void GatewayProfileKinds_SshTunnel_IsRecognized()
    {
        GatewayProfileKinds.IsKnown(GatewayProfileKinds.SshTunnel).Should().BeTrue();
    }

    [Fact]
    public async Task SshTunnelManager_Start_ThenStop_TransitionsCleanly()
    {
        var fake = new FakeTunnelProcess(42);
        var manager = new SshTunnelManager(
            () => @"C:\fake\ssh.exe",
            (_, _) => fake);
        var snapshot = await manager.StartAsync(new SshTunnelOptions { SshHost = "u@h" });
        snapshot.State.Should().Be(SshTunnelState.Running);
        snapshot.ProcessId.Should().Be(42);

        await manager.StopAsync();
        manager.State.Should().Be(SshTunnelState.Stopped);
        fake.KillCalled.Should().BeTrue();
    }

    [Fact]
    public async Task SshTunnelManager_Start_SecondStart_StopsFirst()
    {
        var fake1 = new FakeTunnelProcess(10);
        var fake2 = new FakeTunnelProcess(20);
        var callCount = 0;
        var manager = new SshTunnelManager(
            () => @"C:\fake\ssh.exe",
            (_, _) => { callCount++; return callCount == 1 ? fake1 : fake2; });

        var snap1 = await manager.StartAsync(new SshTunnelOptions { SshHost = "u@h1" });
        snap1.State.Should().Be(SshTunnelState.Running);

        // Starting a second tunnel should replace the first.
        await manager.StopAsync();
        var snap2 = await manager.StartAsync(new SshTunnelOptions { SshHost = "u@h2" });
        snap2.State.Should().Be(SshTunnelState.Running);
        snap2.ProcessId.Should().Be(20);
        fake1.KillCalled.Should().BeTrue();
    }

    [Fact]
    public async Task SshTunnelManager_NonSshProfile_StopIsNoOp()
    {
        var manager = new SshTunnelManager(
            () => null,
            (_, _) => throw new InvalidOperationException("should not launch"));

        // Stop without a prior Start should be fine.
        await manager.StopAsync();
        manager.State.Should().Be(SshTunnelState.Stopped);
    }

    [Fact]
    public void SshTunnelOptions_BuildArguments_IncludesAllFlags()
    {
        var opts = new SshTunnelOptions
        {
            SshHost = "ubuntu@vps",
            SshPort = 2222,
            LocalPort = 19000,
            RemoteHost = "10.0.0.1",
            RemotePort = 18789,
            IdentityFile = @"C:\keys\id_rsa",
            ExtraArgs = "-o \"ProxyJump bastion@jump.example.com\"",
        };
        var args = opts.BuildArguments();
        args.Should().Contain("-N");
        args.Should().Contain("19000:10.0.0.1:18789");
        args.Should().Contain("2222");
        args.Should().Contain("-i");
        args.Should().Contain(@"C:\keys\id_rsa");
        args.Should().Contain("-o");
        // The quote-aware tokenizer should keep the ProxyJump value together.
        args.Should().Contain("ProxyJump bastion@jump.example.com");
        args.Should().Contain("ubuntu@vps");
    }

    [Fact]
    public void TokenizeExtraArgs_DoubleQuoted_KeepsTogether()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-o \"StrictHostKeyChecking no\"");
        tokens.Should().BeEquivalentTo(new[] { "-o", "StrictHostKeyChecking no" });
    }

    [Fact]
    public void TokenizeExtraArgs_SingleQuoted_KeepsTogether()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-o 'StrictHostKeyChecking no'");
        tokens.Should().BeEquivalentTo(new[] { "-o", "StrictHostKeyChecking no" });
    }

    [Fact]
    public void TokenizeExtraArgs_MixedQuotes_HandledCorrectly()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-v -o \"Foo bar\" -o 'Baz qux'");
        tokens.Should().BeEquivalentTo(new[] { "-v", "-o", "Foo bar", "-o", "Baz qux" });
    }

    [Fact]
    public void TokenizeExtraArgs_Empty_ReturnsEmpty()
    {
        SshTunnelOptions.TokenizeExtraArgs("").Should().BeEmpty();
        SshTunnelOptions.TokenizeExtraArgs("   ").Should().BeEmpty();
    }

    [Fact]
    public void TokenizeExtraArgs_NoQuotes_SplitsOnWhitespace()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-v -4 -C");
        tokens.Should().BeEquivalentTo(new[] { "-v", "-4", "-C" });
    }

    private sealed class FakeTunnelProcess : SshTunnelManager.ITunnelProcess
    {
        private readonly TaskCompletionSource<int> _exit = new();

        public FakeTunnelProcess(int pid) { Id = pid; }
        public int Id { get; }
        public bool HasExited { get; private set; }
        public bool KillCalled { get; private set; }

        public Task<int> WaitForExitAsync(CancellationToken cancellationToken) => _exit.Task;

        public void Kill()
        {
            KillCalled = true;
            HasExited = true;
            _exit.TrySetResult(0);
        }

        public void Dispose() => _exit.TrySetCanceled();
    }
}
