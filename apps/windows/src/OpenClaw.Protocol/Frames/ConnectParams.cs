using System.Text.Json.Serialization;

namespace OpenClaw.Protocol.Frames;

/// <summary>
/// Params for the initial <c>connect</c> request frame. Mirrors
/// <c>ConnectParamsSchema</c> in <c>src/gateway/protocol/schema/frames.ts</c>.
/// </summary>
public sealed class ConnectParams
{
    [JsonPropertyName("minProtocol")]
    public required int MinProtocol { get; init; }

    [JsonPropertyName("maxProtocol")]
    public required int MaxProtocol { get; init; }

    [JsonPropertyName("client")]
    public required ConnectClientInfo Client { get; init; }

    [JsonPropertyName("caps")]
    public IReadOnlyList<string>? Caps { get; init; }

    [JsonPropertyName("commands")]
    public IReadOnlyList<string>? Commands { get; init; }

    [JsonPropertyName("permissions")]
    public IReadOnlyDictionary<string, bool>? Permissions { get; init; }

    [JsonPropertyName("pathEnv")]
    public string? PathEnv { get; init; }

    [JsonPropertyName("role")]
    public string? Role { get; init; }

    [JsonPropertyName("scopes")]
    public IReadOnlyList<string>? Scopes { get; init; }

    [JsonPropertyName("device")]
    public ConnectDeviceInfo? Device { get; init; }

    [JsonPropertyName("auth")]
    public ConnectAuthInfo? Auth { get; init; }

    [JsonPropertyName("locale")]
    public string? Locale { get; init; }

    [JsonPropertyName("userAgent")]
    public string? UserAgent { get; init; }
}

public sealed class ConnectClientInfo
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("platform")]
    public required string Platform { get; init; }

    [JsonPropertyName("deviceFamily")]
    public string? DeviceFamily { get; init; }

    [JsonPropertyName("modelIdentifier")]
    public string? ModelIdentifier { get; init; }

    /// <summary>
    /// One of <c>operator</c>, <c>node</c>, <c>webchat</c>, <c>pairing</c>.
    /// For the Windows companion app in node mode we send <c>node</c>.
    /// </summary>
    [JsonPropertyName("mode")]
    public required string Mode { get; init; }

    [JsonPropertyName("instanceId")]
    public string? InstanceId { get; init; }
}

public sealed class ConnectDeviceInfo
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("publicKey")]
    public required string PublicKey { get; init; }

    [JsonPropertyName("signature")]
    public required string Signature { get; init; }

    [JsonPropertyName("signedAt")]
    public required long SignedAt { get; init; }

    [JsonPropertyName("nonce")]
    public required string Nonce { get; init; }
}

public sealed class ConnectAuthInfo
{
    [JsonPropertyName("token")]
    public string? Token { get; init; }

    [JsonPropertyName("bootstrapToken")]
    public string? BootstrapToken { get; init; }

    [JsonPropertyName("deviceToken")]
    public string? DeviceToken { get; init; }

    [JsonPropertyName("password")]
    public string? Password { get; init; }
}
