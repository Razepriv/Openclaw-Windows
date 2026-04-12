namespace OpenClaw.Core.Discovery;

/// <summary>
/// A gateway endpoint discovered on the local network via Bonjour/mDNS or
/// manual entry. Used by the Phase 4 DiscoveryWindow to populate the list
/// the user picks from.
/// </summary>
public sealed class DiscoveredGateway
{
    /// <summary>Bonjour service instance name (or a synthetic id for manual entries).</summary>
    public required string Id { get; init; }

    /// <summary>Human-readable name (e.g. "OpenClaw on Laptop-Lara").</summary>
    public required string DisplayName { get; init; }

    /// <summary>Resolved host name or IP.</summary>
    public required string Host { get; init; }

    /// <summary>WebSocket port.</summary>
    public required int Port { get; init; }

    /// <summary>When true, the endpoint should be dialed with <c>wss://</c>.</summary>
    public bool Tls { get; init; }

    /// <summary>Optional version string from the TXT record.</summary>
    public string? Version { get; init; }

    /// <summary>Optional device id from the TXT record (useful for re-pairing).</summary>
    public string? DeviceId { get; init; }

    /// <summary>Raw TXT record entries. Preserves keys we don't know about yet.</summary>
    public IReadOnlyDictionary<string, string> TxtRecords { get; init; } = new Dictionary<string, string>();

    /// <summary>Timestamp of the last discovery update (UTC).</summary>
    public DateTimeOffset LastSeenAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Build a best-effort WebSocket <see cref="Uri"/> for this endpoint.
    /// </summary>
    public Uri ToUri()
    {
        var scheme = Tls ? "wss" : "ws";
        return new UriBuilder(scheme, Host, Port, "/").Uri;
    }
}
