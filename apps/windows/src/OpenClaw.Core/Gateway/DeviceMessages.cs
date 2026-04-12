using System.Text.Json.Nodes;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Result of <c>device.pair.list</c>. Matches the TypeScript handler in
/// <c>src/gateway/server-methods/devices.ts:117</c>.
/// </summary>
public sealed class DevicePairListResult
{
    public required bool Ok { get; init; }
    public required IReadOnlyList<PendingPairingRequest> Pending { get; init; }
    public required IReadOnlyList<PairedDevice> Paired { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static DevicePairListResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
        Pending = Array.Empty<PendingPairingRequest>(),
        Paired = Array.Empty<PairedDevice>(),
    };
}

/// <summary>
/// A pending pairing request — a device that has connected but is waiting
/// for the operator to approve. Phase 4's <c>PairingWindow</c> shows these
/// so the Windows operator can approve iOS/Android devices.
/// </summary>
public sealed class PendingPairingRequest
{
    public required string RequestId { get; init; }
    public required string DeviceId { get; init; }
    public required string PublicKey { get; init; }
    public string? DisplayName { get; init; }
    public string? Platform { get; init; }
    public string? DeviceFamily { get; init; }
    public string? ClientId { get; init; }
    public string? ClientMode { get; init; }
    public string? Role { get; init; }
    public IReadOnlyList<string>? Scopes { get; init; }
    public string? RemoteIp { get; init; }
    public bool Silent { get; init; }
    public bool IsRepair { get; init; }
    public long Ts { get; init; }
}

/// <summary>
/// A device already paired to the gateway. The exact shape returned by
/// the server is passed through opaquely in <see cref="RawPayload"/> —
/// we surface just the fields the Windows UI needs.
/// </summary>
public sealed class PairedDevice
{
    public required string DeviceId { get; init; }
    public string? DisplayName { get; init; }
    public string? Platform { get; init; }
    public string? Role { get; init; }
    public long? PairedAtMs { get; init; }
    public long? LastSeenMs { get; init; }
    public JsonNode? RawPayload { get; init; }
}

/// <summary>
/// Result of <c>device.pair.approve</c>. When successful, the gateway
/// returns <see cref="RequestId"/> plus the finalized <see cref="Device"/>.
/// </summary>
public sealed class DevicePairApproveResult
{
    public required bool Ok { get; init; }
    public string? RequestId { get; init; }
    public PairedDevice? Device { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static DevicePairApproveResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>Result of <c>device.pair.reject</c> or <c>device.pair.remove</c>.</summary>
public sealed class DevicePairOperationResult
{
    public required bool Ok { get; init; }
    public string? DeviceId { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static DevicePairOperationResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };

    public static DevicePairOperationResult Success(string? deviceId) => new()
    {
        Ok = true,
        DeviceId = deviceId,
    };
}

/// <summary>
/// Typed view of a <c>device.pair.requested</c> broadcast event.
/// Mirrors <c>DevicePairRequestedEventSchema</c>.
/// </summary>
public sealed class DevicePairRequestedEvent
{
    public required string RequestId { get; init; }
    public required string DeviceId { get; init; }
    public required string PublicKey { get; init; }
    public string? DisplayName { get; init; }
    public string? Platform { get; init; }
    public string? DeviceFamily { get; init; }
    public string? ClientId { get; init; }
    public string? ClientMode { get; init; }
    public string? Role { get; init; }
    public IReadOnlyList<string>? Scopes { get; init; }
    public string? RemoteIp { get; init; }
    public bool Silent { get; init; }
    public bool IsRepair { get; init; }
    public long Ts { get; init; }

    public const string EventName = "device.pair.requested";
}

/// <summary>
/// Typed view of a <c>device.pair.resolved</c> broadcast event.
/// </summary>
public sealed class DevicePairResolvedEvent
{
    public required string RequestId { get; init; }
    public required string DeviceId { get; init; }
    public required string Decision { get; init; } // "approved" | "rejected"
    public long Ts { get; init; }

    public const string EventName = "device.pair.resolved";
}
