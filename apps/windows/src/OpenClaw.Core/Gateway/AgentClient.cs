using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Transport-agnostic contract for issuing <c>agent</c> RPCs. The Voice Wake
/// coordinator depends on this interface instead of the concrete
/// <see cref="GatewayClient"/> so it can keep talking to the gateway across
/// reconnects — the gateway connection service swaps its underlying client
/// every reconnect cycle.
/// </summary>
public interface IAgentSender
{
    Task<AgentSendResult> SendAsync(AgentInvocation invocation, CancellationToken cancellationToken = default);
}

/// <summary>
/// Thin wrapper around <see cref="GatewayClient"/> that issues the <c>"agent"</c>
/// method with the exact params shape the OpenClaw gateway expects (see
/// <c>apps/macos/Sources/OpenClaw/GatewayConnection.swift:484</c>).
///
/// This is the method Voice Wake uses to forward a transcribed utterance to the
/// active assistant.
/// </summary>
public sealed class AgentClient : IAgentSender
{
    public const string MethodName = "agent";

    private readonly GatewayClient _client;

    public AgentClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>
    /// Send an agent invocation. Returns an <see cref="AgentSendResult"/>
    /// indicating success and any error details from the gateway response.
    /// </summary>
    public async Task<AgentSendResult> SendAsync(
        AgentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        var message = (invocation.Message ?? string.Empty).Trim();
        if (message.Length == 0)
        {
            return AgentSendResult.Failure("EMPTY", "message is empty");
        }

        var payload = new AgentInvocationDto
        {
            Message = message,
            SessionKey = string.IsNullOrWhiteSpace(invocation.SessionKey) ? "main" : invocation.SessionKey,
            Thinking = string.IsNullOrWhiteSpace(invocation.Thinking) ? "default" : invocation.Thinking,
            Deliver = invocation.Deliver,
            To = invocation.To ?? string.Empty,
            Channel = string.IsNullOrWhiteSpace(invocation.Channel) ? "last" : invocation.Channel,
            IdempotencyKey = string.IsNullOrEmpty(invocation.IdempotencyKey)
                ? Guid.NewGuid().ToString("D")
                : invocation.IdempotencyKey,
            Timeout = invocation.TimeoutSeconds,
        };

        var node = JsonSerializer.SerializeToNode(payload, ProtocolJson.Options);

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                MethodName,
                node,
                timeout: invocation.TimeoutSeconds.HasValue
                    ? TimeSpan.FromSeconds(invocation.TimeoutSeconds.Value + 5)
                    : null,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return AgentSendResult.Failure("TRANSPORT", ex.Message);
        }

        if (response.Ok)
        {
            return AgentSendResult.Success(response.Payload);
        }

        var code = response.Error?.Code ?? "UNKNOWN";
        var message2 = response.Error?.Message ?? "agent invocation failed";
        return AgentSendResult.Failure(code, message2);
    }
}

/// <summary>
/// Strongly-typed agent invocation. Mirrors macOS <c>GatewayAgentInvocation</c>.
/// </summary>
public sealed class AgentInvocation
{
    public required string Message { get; init; }
    public string? SessionKey { get; init; } = "main";
    public string? Thinking { get; init; } = "default";
    public bool Deliver { get; init; }
    public string? To { get; init; }
    public string? Channel { get; init; } = "webchat";
    public int? TimeoutSeconds { get; init; }
    public string? IdempotencyKey { get; init; }
}

/// <summary>
/// Result envelope returned by <see cref="AgentClient.SendAsync"/>.
/// </summary>
public sealed class AgentSendResult
{
    public required bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public JsonNode? Payload { get; init; }

    public static AgentSendResult Success(JsonNode? payload) => new()
    {
        Ok = true,
        Payload = payload,
    };

    public static AgentSendResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

internal sealed class AgentInvocationDto
{
    [JsonPropertyName("message")]
    public required string Message { get; init; }

    [JsonPropertyName("sessionKey")]
    public required string SessionKey { get; init; }

    [JsonPropertyName("thinking")]
    public required string Thinking { get; init; }

    [JsonPropertyName("deliver")]
    public bool Deliver { get; init; }

    [JsonPropertyName("to")]
    public required string To { get; init; }

    [JsonPropertyName("channel")]
    public required string Channel { get; init; }

    [JsonPropertyName("idempotencyKey")]
    public required string IdempotencyKey { get; init; }

    [JsonPropertyName("timeout")]
    public int? Timeout { get; init; }
}
