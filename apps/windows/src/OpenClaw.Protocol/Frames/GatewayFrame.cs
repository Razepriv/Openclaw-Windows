using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OpenClaw.Protocol.Frames;

/// <summary>
/// Discriminated union of every top-level gateway WebSocket frame.
/// Mirrors <c>GatewayFrameSchema</c> in <c>src/gateway/protocol/schema/frames.ts</c>.
/// Top-level types: <c>req</c>, <c>res</c>, <c>event</c>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(RequestFrame), typeDiscriminator: "req")]
[JsonDerivedType(typeof(ResponseFrame), typeDiscriminator: "res")]
[JsonDerivedType(typeof(EventFrame), typeDiscriminator: "event")]
public abstract class GatewayFrame
{
    /// <summary>
    /// Serialize a frame with the OpenClaw JSON options (camelCase, no nulls).
    /// We serialize through the base <see cref="GatewayFrame"/> type so the
    /// <see cref="JsonPolymorphicAttribute"/> discriminator ("type") is emitted.
    /// Calling the overload that infers the runtime type bypasses polymorphism.
    /// </summary>
    public string Serialize() => JsonSerializer.Serialize<GatewayFrame>(this, ProtocolJson.Options);

    /// <summary>
    /// Parse an incoming frame by inspecting the <c>type</c> discriminator.
    /// Returns null if the payload is not a recognized frame type.
    /// </summary>
    public static GatewayFrame? Parse(string json)
    {
        var node = JsonNode.Parse(json);
        if (node is not JsonObject obj || obj["type"] is not JsonValue typeValue)
        {
            return null;
        }

        var type = typeValue.GetValue<string>();
        return type switch
        {
            "req" => obj.Deserialize<RequestFrame>(ProtocolJson.Options),
            "res" => obj.Deserialize<ResponseFrame>(ProtocolJson.Options),
            "event" => obj.Deserialize<EventFrame>(ProtocolJson.Options),
            _ => null,
        };
    }
}

/// <summary>
/// Client → server request frame. Matches <c>RequestFrameSchema</c>.
/// </summary>
public sealed class RequestFrame : GatewayFrame
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("method")]
    public required string Method { get; init; }

    [JsonPropertyName("params")]
    public JsonNode? Params { get; init; }
}

/// <summary>
/// Server → client (or peer → peer) response frame. Matches <c>ResponseFrameSchema</c>.
/// When <see cref="Ok"/> is true, <see cref="Payload"/> carries the method result.
/// When false, <see cref="Error"/> carries the typed error shape.
/// </summary>
public sealed class ResponseFrame : GatewayFrame
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("ok")]
    public required bool Ok { get; init; }

    [JsonPropertyName("payload")]
    public JsonNode? Payload { get; init; }

    [JsonPropertyName("error")]
    public ErrorShape? Error { get; init; }
}

/// <summary>
/// Server → client event push frame. Matches <c>EventFrameSchema</c>.
/// </summary>
public sealed class EventFrame : GatewayFrame
{
    [JsonPropertyName("event")]
    public required string Event { get; init; }

    [JsonPropertyName("payload")]
    public JsonNode? Payload { get; init; }

    [JsonPropertyName("seq")]
    public long? Seq { get; init; }

    [JsonPropertyName("stateVersion")]
    public JsonNode? StateVersion { get; init; }
}
