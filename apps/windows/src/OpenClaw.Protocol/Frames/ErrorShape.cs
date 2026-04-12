using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OpenClaw.Protocol.Frames;

/// <summary>
/// Error envelope carried by <see cref="ResponseFrame"/> when <c>ok = false</c>.
/// Mirrors the <c>ErrorShape</c> schema in <c>src/gateway/protocol/schema/frames.ts</c>.
/// </summary>
public sealed class ErrorShape
{
    [JsonPropertyName("code")]
    public required string Code { get; init; }

    [JsonPropertyName("message")]
    public required string Message { get; init; }

    [JsonPropertyName("details")]
    public JsonNode? Details { get; init; }

    [JsonPropertyName("retryable")]
    public bool? Retryable { get; init; }

    [JsonPropertyName("retryAfterMs")]
    public int? RetryAfterMs { get; init; }
}
