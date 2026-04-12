using System.Text.Json.Serialization;

namespace OpenClaw.Core.Remote;

/// <summary>
/// Phase 7: a single stored gateway target. Profiles let users keep a list
/// of reachable gateways (local LAN, Tailscale-hosted, SSH-tunneled remote)
/// and switch between them without editing <c>openclaw.json</c> by hand.
/// One profile at a time is "active"; the connection service dials that
/// profile's <see cref="Host"/> / <see cref="Port"/> / <see cref="Tls"/>
/// on each reconnect.
/// </summary>
public sealed class GatewayProfile
{
    /// <summary>Stable identifier — used as the active-profile key. Required.</summary>
    [JsonPropertyName("id")]
    public required string Id { get; set; }

    /// <summary>Human-readable display name shown in the Remote Gateways window.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    /// <summary>
    /// Profile kind — "local", "tailscale", "ssh-tunnel", or "manual".
    /// Purely informational (used by the UI to decide what icon + extra
    /// fields to render); the connection service only cares about
    /// <see cref="Host"/> / <see cref="Port"/> / <see cref="Tls"/>.
    /// </summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = GatewayProfileKinds.Manual;

    [JsonPropertyName("host")]
    public string Host { get; set; } = "127.0.0.1";

    [JsonPropertyName("port")]
    public int Port { get; set; } = 18789;

    [JsonPropertyName("tls")]
    public bool Tls { get; set; }

    [JsonPropertyName("token")]
    public string? Token { get; set; }

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    [JsonPropertyName("tlsFingerprints")]
    public List<string> TlsFingerprints { get; set; } = new();

    /// <summary>
    /// SSH tunnel config, used when <see cref="Kind"/> is
    /// <see cref="GatewayProfileKinds.SshTunnel"/>. The Windows tray starts
    /// this tunnel before dialing <see cref="Host"/>:<see cref="Port"/>.
    /// </summary>
    [JsonPropertyName("sshTunnel")]
    public SshTunnelOptions? SshTunnel { get; set; }

    /// <summary>
    /// Tailscale metadata — populated when this profile was added via the
    /// "Add Tailscale gateway" flow. Informational only.
    /// </summary>
    [JsonPropertyName("tailscale")]
    public TailscalePeerReference? Tailscale { get; set; }

    public GatewayProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Kind = Kind,
        Host = Host,
        Port = Port,
        Tls = Tls,
        Token = Token,
        Password = Password,
        TlsFingerprints = TlsFingerprints.ToList(),
        SshTunnel = SshTunnel?.Clone(),
        Tailscale = Tailscale?.Clone(),
    };
}

/// <summary>
/// Canonical <c>kind</c> strings for <see cref="GatewayProfile.Kind"/>.
/// Using constants rather than an enum keeps the JSON persisted shape
/// stable across renames and lets the UI ignore unknown kinds gracefully.
/// </summary>
public static class GatewayProfileKinds
{
    public const string Local = "local";
    public const string Manual = "manual";
    public const string Tailscale = "tailscale";
    public const string SshTunnel = "ssh-tunnel";

    public static readonly IReadOnlyList<string> All = new[] { Local, Manual, Tailscale, SshTunnel };

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind);
}

/// <summary>
/// Minimal reference to a Tailscale peer — captured from
/// <c>tailscale status --json</c>. Stored on the profile so the UI can
/// show "last seen", "Funnel on", etc. without re-querying Tailscale.
/// </summary>
public sealed class TailscalePeerReference
{
    [JsonPropertyName("nodeId")]
    public string? NodeId { get; set; }

    [JsonPropertyName("hostName")]
    public string? HostName { get; set; }

    [JsonPropertyName("dnsName")]
    public string? DnsName { get; set; }

    [JsonPropertyName("tailnetIp")]
    public string? TailnetIp { get; set; }

    [JsonPropertyName("exposesGateway")]
    public bool ExposesGateway { get; set; }

    public TailscalePeerReference Clone() => new()
    {
        NodeId = NodeId,
        HostName = HostName,
        DnsName = DnsName,
        TailnetIp = TailnetIp,
        ExposesGateway = ExposesGateway,
    };
}
