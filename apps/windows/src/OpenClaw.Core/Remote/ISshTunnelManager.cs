namespace OpenClaw.Core.Remote;

/// <summary>
/// Transport-agnostic contract for launching and supervising an SSH
/// tunnel that forwards a local port to a remote gateway's loopback
/// endpoint. The concrete <see cref="SshTunnelManager"/> shells out to
/// <c>ssh.exe</c>; unit tests inject a fake that records commands
/// without launching a real process.
/// </summary>
public interface ISshTunnelManager
{
    /// <summary>Current state of a managed tunnel.</summary>
    SshTunnelState State { get; }

    /// <summary>Absolute path to the <c>ssh.exe</c> binary that will be used, or null if not installed.</summary>
    string? ResolveExecutable();

    /// <summary>
    /// Start a tunnel with the given options. Returns the initial state
    /// snapshot — either <see cref="SshTunnelState.Starting"/> /
    /// <see cref="SshTunnelState.Running"/> on success, or
    /// <see cref="SshTunnelState.Failed"/> with <c>LastError</c> set.
    /// </summary>
    Task<SshTunnelSnapshot> StartAsync(SshTunnelOptions options, CancellationToken cancellationToken = default);

    /// <summary>Stop the running tunnel. No-op if none.</summary>
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>Observable snapshot of the current tunnel (or a disconnected one).</summary>
    SshTunnelSnapshot GetSnapshot();
}

/// <summary>Lifecycle state of the managed SSH tunnel.</summary>
public enum SshTunnelState
{
    Disconnected,
    Starting,
    Running,
    Failed,
    Stopped,
}

/// <summary>Immutable snapshot of the tunnel state and options.</summary>
public sealed class SshTunnelSnapshot
{
    public required SshTunnelState State { get; init; }
    public SshTunnelOptions? Options { get; init; }
    public int? ProcessId { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public string? LastError { get; init; }
    public int RestartCount { get; init; }
}
