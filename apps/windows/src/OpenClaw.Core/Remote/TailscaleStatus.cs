using System.Text.Json.Nodes;

namespace OpenClaw.Core.Remote;

/// <summary>
/// Snapshot of <c>tailscale status --json</c> reduced to the fields the
/// Windows tray renders in the Remote Gateways window. The raw JSON is
/// preserved in <see cref="RawPayload"/> so the UI can drill in to less
/// common fields without reshaping the model.
/// </summary>
public sealed class TailscaleStatusSnapshot
{
    public required bool Ok { get; init; }
    public string? Backend { get; init; }
    public bool Installed { get; init; }
    public TailscaleSelf? Self { get; init; }
    public IReadOnlyList<TailscalePeer> Peers { get; init; } = Array.Empty<TailscalePeer>();
    public JsonNode? RawPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static TailscaleStatusSnapshot Failure(string code, string message) => new()
    {
        Ok = false,
        Installed = false,
        ErrorCode = code,
        ErrorMessage = message,
    };

    public static TailscaleStatusSnapshot NotInstalled() => new()
    {
        Ok = false,
        Installed = false,
        ErrorCode = "NOT_INSTALLED",
        ErrorMessage = "tailscale.exe was not found on PATH or in the default install location",
    };
}

/// <summary>The local device's Tailscale identity as reported by <c>status --json</c>.</summary>
public sealed class TailscaleSelf
{
    public string? HostName { get; init; }
    public string? DnsName { get; init; }
    public string? Id { get; init; }
    public IReadOnlyList<string> TailscaleIps { get; init; } = Array.Empty<string>();
    public bool? Online { get; init; }
}

/// <summary>A peer device on the tailnet.</summary>
public sealed class TailscalePeer
{
    public required string Id { get; init; }
    public string? HostName { get; init; }
    public string? DnsName { get; init; }
    public string? OS { get; init; }
    public IReadOnlyList<string> TailscaleIps { get; init; } = Array.Empty<string>();
    public bool Online { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>Primary tailnet IP or null.</summary>
    public string? PrimaryIp => TailscaleIps.Count > 0 ? TailscaleIps[0] : null;
}
