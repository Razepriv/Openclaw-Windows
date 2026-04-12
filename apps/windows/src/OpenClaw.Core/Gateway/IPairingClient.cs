namespace OpenClaw.Core.Gateway;

/// <summary>
/// Transport-agnostic contract for the <c>device.pair.*</c> RPCs and the
/// associated event stream. The Windows tray uses this both to manage
/// pairing for other devices (iOS, Android) and to handle its own pairing
/// lifecycle.
/// </summary>
public interface IPairingClient
{
    Task<DevicePairListResult> ListAsync(CancellationToken cancellationToken = default);

    Task<DevicePairApproveResult> ApproveAsync(string requestId, CancellationToken cancellationToken = default);

    Task<DevicePairOperationResult> RejectAsync(string requestId, CancellationToken cancellationToken = default);

    Task<DevicePairOperationResult> RemoveAsync(string deviceId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Typed stream of <c>device.pair.*</c> events. Phase 4 uses this to
/// surface incoming pairing requests in the tray window.
/// </summary>
public interface IPairingEventStream
{
    /// <summary>Raised when a new pairing request is pending operator approval.</summary>
    event EventHandler<DevicePairRequestedEvent>? RequestReceived;

    /// <summary>Raised when a pending request is approved or rejected.</summary>
    event EventHandler<DevicePairResolvedEvent>? RequestResolved;
}
