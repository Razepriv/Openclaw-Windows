using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Thin wrapper around <see cref="GatewayClient"/> that issues the
/// <c>"chat.send"</c> RPC with the exact params shape the OpenClaw gateway
/// expects (see <c>src/gateway/protocol/schema/logs-chat.ts:35</c>).
///
/// Phase 3 Talk Mode calls this to forward the user utterance; the assistant
/// reply arrives asynchronously through <see cref="IChatEventStream"/>.
/// </summary>
public sealed class ChatClient : IChatSender
{
    public const string SendMethod = "chat.send";
    public const string AbortMethod = "chat.abort";

    private readonly GatewayClient _client;

    public ChatClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<ChatSendResult> SendAsync(
        ChatSendRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var message = (request.Message ?? string.Empty).Trim();
        if (message.Length == 0)
        {
            return ChatSendResult.Failure("EMPTY", "message is empty");
        }

        var dto = new ChatSendDto
        {
            SessionKey = string.IsNullOrWhiteSpace(request.SessionKey) ? "main" : request.SessionKey,
            Message = message,
            Thinking = string.IsNullOrWhiteSpace(request.Thinking) ? null : request.Thinking,
            Deliver = request.Deliver,
            TimeoutMs = request.TimeoutMs,
            IdempotencyKey = string.IsNullOrEmpty(request.IdempotencyKey)
                ? Guid.NewGuid().ToString("D")
                : request.IdempotencyKey,
            Attachments = Array.Empty<object>(),
        };

        var node = JsonSerializer.SerializeToNode(dto, ProtocolJson.Options);

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                SendMethod,
                node,
                timeout: request.TimeoutMs.HasValue
                    ? TimeSpan.FromMilliseconds(request.TimeoutMs.Value + 5_000)
                    : null,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ChatSendResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok)
        {
            var code = response.Error?.Code ?? "UNKNOWN";
            var msg = response.Error?.Message ?? "chat.send failed";
            return ChatSendResult.Failure(code, msg);
        }

        // Extract runId from payload if present — servers include it.
        string? runId = null;
        if (response.Payload is JsonObject payloadObj)
        {
            runId = payloadObj["runId"]?.GetValue<string>();
        }
        return ChatSendResult.Success(runId, response.Payload);
    }

    /// <summary>
    /// Best-effort <c>chat.abort</c> for a specific run. Returns <c>true</c> if
    /// the gateway reported success. Used by Talk Mode barge-in to stop
    /// in-flight assistant generation.
    /// </summary>
    public async Task<bool> AbortAsync(
        string sessionKey,
        string runId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var dto = new ChatAbortDto { SessionKey = sessionKey, RunId = runId };
        var node = JsonSerializer.SerializeToNode(dto, ProtocolJson.Options);

        try
        {
            var response = await _client.RequestAsync(
                AbortMethod,
                node,
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return response.Ok;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    private sealed class ChatSendDto
    {
        [JsonPropertyName("sessionKey")]
        public required string SessionKey { get; init; }

        [JsonPropertyName("message")]
        public required string Message { get; init; }

        [JsonPropertyName("thinking")]
        public string? Thinking { get; init; }

        [JsonPropertyName("deliver")]
        public bool? Deliver { get; init; }

        [JsonPropertyName("timeoutMs")]
        public int? TimeoutMs { get; init; }

        [JsonPropertyName("idempotencyKey")]
        public required string IdempotencyKey { get; init; }

        [JsonPropertyName("attachments")]
        public object[] Attachments { get; init; } = Array.Empty<object>();
    }

    private sealed class ChatAbortDto
    {
        [JsonPropertyName("sessionKey")]
        public required string SessionKey { get; init; }

        [JsonPropertyName("runId")]
        public required string RunId { get; init; }
    }
}
