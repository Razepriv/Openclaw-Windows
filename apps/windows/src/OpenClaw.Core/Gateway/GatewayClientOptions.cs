using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Options controlling the <see cref="GatewayClient"/> connection handshake.
/// </summary>
public sealed class GatewayClientOptions
{
    /// <summary>WS endpoint, e.g. <c>ws://127.0.0.1:18789/</c> or <c>wss://host:18789/</c>.</summary>
    public required Uri Endpoint { get; init; }

    /// <summary>Connect params sent in the initial <c>connect</c> request.</summary>
    public required ConnectParams Connect { get; init; }

    /// <summary>
    /// Optional pinned server SPKI SHA-256 fingerprints (hex, lowercase, no separators).
    /// When non-empty, any TLS handshake whose leaf certificate fingerprint is NOT in this
    /// set is rejected, regardless of normal chain validation.
    /// </summary>
    public IReadOnlyList<string> TlsFingerprints { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Optional <c>Authorization: Bearer ...</c> header token sent on the HTTP upgrade.
    /// Many gateway authentication modes prefer the token inside <see cref="ConnectParams"/>
    /// but we honor both paths.
    /// </summary>
    public string? BearerToken { get; init; }

    /// <summary>Abort the handshake if hello-ok isn't received within this window.</summary>
    public TimeSpan HandshakeTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Default timeout for outbound request/response round-trips.</summary>
    public TimeSpan DefaultRequestTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Buffer size for inbound WebSocket frame reads.</summary>
    public int ReceiveBufferSize { get; init; } = 64 * 1024;

    /// <summary>Reconnect policy. Null disables auto-reconnect.</summary>
    public ReconnectPolicy? Reconnect { get; init; } = new();
}
