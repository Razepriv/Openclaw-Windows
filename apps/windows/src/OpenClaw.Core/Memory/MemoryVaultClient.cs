using System.Text.Json.Nodes;
using OpenClaw.Core.Gateway;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Memory;

/// <summary>
/// Concrete <see cref="IMemoryVaultClient"/> that calls
/// <c>doctor.memory.dreamDiary</c> on the live gateway. Constructed
/// fresh per reconnect like the other Phase 5+ clients.
/// </summary>
public sealed class MemoryVaultClient : IMemoryVaultClient
{
    public const string DreamDiaryMethod = "doctor.memory.dreamDiary";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly GatewayClient _client;

    public MemoryVaultClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<DreamDiaryResult> GetDreamDiaryAsync(CancellationToken cancellationToken = default)
    {
        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                DreamDiaryMethod,
                parameters: JsonNode.Parse("{}"),
                timeout: Timeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return DreamDiaryResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return DreamDiaryResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "doctor.memory.dreamDiary failed");
        }

        return new DreamDiaryResult
        {
            Ok = true,
            AgentId = payload["agentId"]?.GetValue<string>(),
            Found = payload["found"]?.GetValue<bool>() ?? false,
            Content = payload["content"]?.GetValue<string>(),
            UpdatedAtMs = payload["updatedAtMs"]?.GetValue<long>(),
        };
    }
}
