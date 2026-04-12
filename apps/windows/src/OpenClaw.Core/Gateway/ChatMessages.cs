using System.Text.Json.Nodes;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Strongly-typed request for <c>chat.send</c>. Mirrors the TypeScript
/// <c>ChatSendParamsSchema</c> in
/// <c>src/gateway/protocol/schema/logs-chat.ts:35</c>.
/// </summary>
public sealed class ChatSendRequest
{
    public string SessionKey { get; init; } = "main";
    public required string Message { get; init; }
    public string? Thinking { get; init; } = "low";
    public bool? Deliver { get; init; }
    public int? TimeoutMs { get; init; }

    /// <summary>
    /// Unique id for idempotency replay protection. Auto-generated when left null.
    /// </summary>
    public string? IdempotencyKey { get; init; }
}

/// <summary>
/// Result envelope for <c>chat.send</c>. <see cref="RunId"/> is the server-assigned
/// correlation id — Voice/Talk Mode uses it to subscribe to the matching
/// <c>chat</c> event stream.
/// </summary>
public sealed class ChatSendResult
{
    public required bool Ok { get; init; }
    public string? RunId { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public JsonNode? Payload { get; init; }

    public static ChatSendResult Success(string? runId, JsonNode? payload) => new()
    {
        Ok = true,
        RunId = runId,
        Payload = payload,
    };

    public static ChatSendResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>
/// A single server-pushed <c>chat</c> event for a specific <see cref="RunId"/>.
/// Mirrors the TypeScript <c>ChatEventSchema</c> in
/// <c>src/gateway/protocol/schema/logs-chat.ts:71</c>.
/// </summary>
public sealed class ChatEvent
{
    public required string RunId { get; init; }
    public required string SessionKey { get; init; }
    public required long Seq { get; init; }
    public required ChatEventState State { get; init; }

    /// <summary>Opaque assistant message body (populated on <c>delta</c> and <c>final</c>).</summary>
    public JsonNode? Message { get; init; }

    public string? ErrorMessage { get; init; }
    public string? ErrorKind { get; init; }
    public string? StopReason { get; init; }

    /// <summary>
    /// Best-effort extraction of the assistant text from <see cref="Message"/>.
    /// Handles both the macOS shape (<c>content: [{type, text}]</c>) and flat
    /// <c>text</c> or <c>content: string</c> fallbacks. Returns empty string if
    /// nothing usable is present.
    /// </summary>
    public string ExtractText()
    {
        if (Message is null) return string.Empty;

        // Shape 1: message.content is an array of blocks with text field
        if (Message["content"] is JsonArray array)
        {
            var parts = new List<string>();
            foreach (var block in array)
            {
                var text = block?["text"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(text)) parts.Add(text);
            }
            if (parts.Count > 0) return string.Join("\n", parts);
        }

        // Shape 2: message.content is a flat string
        if (Message["content"] is JsonValue contentValue &&
            contentValue.TryGetValue<string>(out var contentString))
        {
            return contentString ?? string.Empty;
        }

        // Shape 3: message.text is a flat string
        if (Message["text"] is JsonValue textValue &&
            textValue.TryGetValue<string>(out var text2))
        {
            return text2 ?? string.Empty;
        }

        return string.Empty;
    }
}

/// <summary>Chat event state discriminator. Mirrors the server's state literals.</summary>
public enum ChatEventState
{
    /// <summary>Streaming partial update while the assistant is still generating.</summary>
    Delta,
    /// <summary>Assistant run completed successfully.</summary>
    Final,
    /// <summary>User aborted via <c>chat.abort</c>.</summary>
    Aborted,
    /// <summary>Run errored (model error, timeout, refusal, etc.).</summary>
    Error,
}
