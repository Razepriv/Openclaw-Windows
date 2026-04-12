using System.Text.Json.Nodes;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Result of <c>health</c> RPC. The gateway returns a rich object with
/// overall status, runtime info, and channel health; Phase 4 only needs the
/// top-level summary and a raw blob it can render in the tray.
/// Reference: <c>src/gateway/server-methods/health.ts</c>.
/// </summary>
public sealed class HealthSnapshot
{
    public required bool Ok { get; init; }
    public string? Status { get; init; }
    public long? Timestamp { get; init; }
    public string? Version { get; init; }
    public int? UptimeMs { get; init; }
    public JsonNode? RawPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static HealthSnapshot Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>
/// Minimal interface over the health RPC — used by the gateway connection
/// service to probe a gateway before committing to it (TCP probe + health
/// handshake = strong signal the endpoint is a real OpenClaw gateway).
/// </summary>
public interface IHealthClient
{
    Task<HealthSnapshot> GetHealthAsync(bool probe = false, CancellationToken cancellationToken = default);
}
