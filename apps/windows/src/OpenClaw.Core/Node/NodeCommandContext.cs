namespace OpenClaw.Core.Node;

/// <summary>
/// Context passed to a <see cref="INodeCommandHandler"/> during an invoke.
/// Carries the caller identity and the logical request id for logging/telemetry.
/// </summary>
public sealed class NodeCommandContext
{
    public required string RequestId { get; init; }
    public string? CallerSessionId { get; init; }
    public string? CallerRole { get; init; }
    public DateTimeOffset ReceivedAt { get; init; } = DateTimeOffset.UtcNow;
}
