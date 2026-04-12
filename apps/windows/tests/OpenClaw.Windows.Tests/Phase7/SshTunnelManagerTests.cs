using FluentAssertions;
using OpenClaw.Core.Remote;

namespace OpenClaw.Windows.Tests.Phase7;

public sealed class SshTunnelManagerTests
{
    [Fact]
    public async Task StartAsync_ResolverReturnsNull_ReturnsFailedSnapshot()
    {
        var manager = new SshTunnelManager(
            () => null,
            (_, _) => throw new InvalidOperationException("launcher should not be called"));
        var snapshot = await manager.StartAsync(new SshTunnelOptions { SshHost = "u@h" });
        snapshot.State.Should().Be(SshTunnelState.Failed);
        snapshot.LastError.Should().Contain("ssh.exe");
    }

    [Fact]
    public async Task StartAsync_LauncherThrows_ReturnsFailedSnapshot()
    {
        var manager = new SshTunnelManager(
            () => @"C:\fake\ssh.exe",
            (_, _) => throw new InvalidOperationException("nope"));
        var snapshot = await manager.StartAsync(new SshTunnelOptions { SshHost = "u@h" });
        snapshot.State.Should().Be(SshTunnelState.Failed);
        snapshot.LastError.Should().Be("nope");
    }

    [Fact]
    public async Task StartAsync_HappyPath_SetsRunningState()
    {
        var fake = new FakeTunnelProcess(pid: 1234);
        IReadOnlyList<string>? capturedArgs = null;
        string? capturedExec = null;
        var manager = new SshTunnelManager(
            () => @"C:\fake\ssh.exe",
            (exe, args) =>
            {
                capturedExec = exe;
                capturedArgs = args;
                return fake;
            });

        var snapshot = await manager.StartAsync(new SshTunnelOptions { SshHost = "ubuntu@host" });
        snapshot.State.Should().Be(SshTunnelState.Running);
        snapshot.ProcessId.Should().Be(1234);
        snapshot.Options.Should().NotBeNull();
        snapshot.Options!.SshHost.Should().Be("ubuntu@host");
        capturedExec.Should().Be(@"C:\fake\ssh.exe");
        capturedArgs.Should().NotBeNull();
        capturedArgs!.Should().Contain("-N");
        capturedArgs.Should().Contain("ubuntu@host");
    }

    [Fact]
    public async Task StopAsync_AfterStart_KillsProcessAndReturnsStopped()
    {
        var fake = new FakeTunnelProcess(pid: 2222);
        var manager = new SshTunnelManager(
            () => @"C:\fake\ssh.exe",
            (_, _) => fake);
        await manager.StartAsync(new SshTunnelOptions { SshHost = "u@h" });

        await manager.StopAsync();
        fake.KillCalled.Should().BeTrue();
        manager.State.Should().Be(SshTunnelState.Stopped);
    }

    [Fact]
    public async Task StartAsync_RejectsNullOptions()
    {
        var manager = new SshTunnelManager(() => null, (_, _) => throw new InvalidOperationException());
        var act = async () => await manager.StartAsync(null!);
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void GetSnapshot_BeforeStart_ReturnsDisconnected()
    {
        var manager = new SshTunnelManager(() => null, (_, _) => throw new InvalidOperationException());
        var snap = manager.GetSnapshot();
        snap.State.Should().Be(SshTunnelState.Disconnected);
        snap.ProcessId.Should().BeNull();
    }

    private sealed class FakeTunnelProcess : SshTunnelManager.ITunnelProcess
    {
        private readonly TaskCompletionSource<int> _exit = new();

        public FakeTunnelProcess(int pid)
        {
            Id = pid;
        }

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

        public void Dispose()
        {
            _exit.TrySetCanceled();
        }
    }
}
