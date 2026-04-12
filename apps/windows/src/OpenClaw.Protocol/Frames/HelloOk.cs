using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OpenClaw.Protocol.Frames;

/// <summary>
/// Payload carried inside the connect <see cref="ResponseFrame"/>.
/// Matches <c>HelloOkSchema</c> in <c>src/gateway/protocol/schema/frames.ts</c>.
/// </summary>
public sealed class HelloOk
{
    public const string TypeLiteral = "hello-ok";

    [JsonPropertyName("type")]
    public string Type { get; init; } = TypeLiteral;

    [JsonPropertyName("protocol")]
    public required int Protocol { get; init; }

    [JsonPropertyName("server")]
    public required HelloServer Server { get; init; }

    [JsonPropertyName("features")]
    public required HelloFeatures Features { get; init; }

    /// <summary>Opaque snapshot blob — we preserve it as a raw JSON node.</summary>
    [JsonPropertyName("snapshot")]
    public JsonNode? Snapshot { get; init; }

    [JsonPropertyName("canvasHostUrl")]
    public string? CanvasHostUrl { get; init; }

    [JsonPropertyName("auth")]
    public HelloAuth? Auth { get; init; }

    [JsonPropertyName("policy")]
    public required HelloPolicy Policy { get; init; }
}

public sealed class HelloServer
{
    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("connId")]
    public required string ConnId { get; init; }
}

public sealed class HelloFeatures
{
    [JsonPropertyName("methods")]
    public required IReadOnlyList<string> Methods { get; init; }

    [JsonPropertyName("events")]
    public required IReadOnlyList<string> Events { get; init; }
}

public sealed class HelloAuth
{
    [JsonPropertyName("deviceToken")]
    public required string DeviceToken { get; init; }

    [JsonPropertyName("role")]
    public required string Role { get; init; }

    [JsonPropertyName("scopes")]
    public required IReadOnlyList<string> Scopes { get; init; }

    [JsonPropertyName("issuedAtMs")]
    public long? IssuedAtMs { get; init; }

    [JsonPropertyName("deviceTokens")]
    public IReadOnlyList<HelloDeviceToken>? DeviceTokens { get; init; }
}

public sealed class HelloDeviceToken
{
    [JsonPropertyName("deviceToken")]
    public required string DeviceToken { get; init; }

    [JsonPropertyName("role")]
    public required string Role { get; init; }

    [JsonPropertyName("scopes")]
    public required IReadOnlyList<string> Scopes { get; init; }

    [JsonPropertyName("issuedAtMs")]
    public required long IssuedAtMs { get; init; }
}

public sealed class HelloPolicy
{
    [JsonPropertyName("maxPayload")]
    public required int MaxPayload { get; init; }

    [JsonPropertyName("maxBufferedBytes")]
    public required int MaxBufferedBytes { get; init; }

    [JsonPropertyName("tickIntervalMs")]
    public required int TickIntervalMs { get; init; }
}
