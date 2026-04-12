namespace OpenClaw.Core.Remote;

/// <summary>
/// Transport-agnostic contract for querying the local Tailscale daemon.
/// The Windows tray depends on this interface so unit tests can inject
/// a fake that returns canned JSON without launching <c>tailscale.exe</c>.
/// </summary>
public interface ITailscaleClient
{
    /// <summary>Return the parsed <c>tailscale status --json</c> snapshot.</summary>
    Task<TailscaleStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Absolute path to the <c>tailscale.exe</c> binary that will be used,
    /// or <c>null</c> if the binary is not installed. Cheap to call — used
    /// by the Remote Gateways window to show "Tailscale not installed"
    /// without actually invoking the subprocess.
    /// </summary>
    string? ResolveExecutable();
}
