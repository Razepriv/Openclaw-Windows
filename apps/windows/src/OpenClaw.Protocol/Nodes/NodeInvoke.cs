using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OpenClaw.Protocol.Nodes;

/// <summary>
/// Params for a <c>node.invoke</c> request — the gateway asks a paired device node
/// to execute a locally-scoped capability like <c>system.run</c> or <c>camera.snap</c>.
/// </summary>
public sealed class NodeInvokeParams
{
    [JsonPropertyName("nodeId")]
    public string? NodeId { get; init; }

    [JsonPropertyName("command")]
    public required string Command { get; init; }

    [JsonPropertyName("params")]
    public JsonNode? Params { get; init; }

    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }

    [JsonPropertyName("timeoutMs")]
    public int? TimeoutMs { get; init; }
}

/// <summary>
/// Standard result envelope returned by a node capability handler.
/// The gateway wraps it inside the top-level <c>res</c> frame.
/// </summary>
public sealed class NodeInvokeResult
{
    [JsonPropertyName("ok")]
    public required bool Ok { get; init; }

    [JsonPropertyName("value")]
    public JsonNode? Value { get; init; }

    [JsonPropertyName("error")]
    public NodeInvokeError? Error { get; init; }

    public static NodeInvokeResult Success(JsonNode? value) => new() { Ok = true, Value = value };

    public static NodeInvokeResult Failure(string code, string message, JsonNode? details = null)
        => new()
        {
            Ok = false,
            Error = new NodeInvokeError { Code = code, Message = message, Details = details },
        };
}

public sealed class NodeInvokeError
{
    [JsonPropertyName("code")]
    public required string Code { get; init; }

    [JsonPropertyName("message")]
    public required string Message { get; init; }

    [JsonPropertyName("details")]
    public JsonNode? Details { get; init; }
}
