using System.Text.Json.Nodes;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Concrete <see cref="IHealthClient"/> that wraps a live
/// <see cref="GatewayClient"/>. Phase 4's connection service uses this to
/// periodically probe the active gateway (once every few seconds) and surface
/// the result in the tray tooltip.
/// </summary>
public sealed class HealthClient : IHealthClient
{
    public const string MethodName = "health";

    private readonly GatewayClient _client;

    public HealthClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<HealthSnapshot> GetHealthAsync(bool probe = false, CancellationToken cancellationToken = default)
    {
        var paramsNode = probe
            ? JsonNode.Parse("""{"probe":true}""")
            : JsonNode.Parse("{}");

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                MethodName,
                paramsNode,
                timeout: TimeSpan.FromSeconds(probe ? 15 : 5),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return HealthSnapshot.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return HealthSnapshot.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "health RPC failed");
        }

        return new HealthSnapshot
        {
            Ok = true,
            Status = payload["status"]?.GetValue<string>()
                   ?? payload["overall"]?.GetValue<string>()
                   ?? "ok",
            Timestamp = payload["ts"]?.GetValue<long>()
                     ?? payload["timestamp"]?.GetValue<long>(),
            Version = payload["version"]?.GetValue<string>()
                    ?? (payload["server"] as JsonObject)?["version"]?.GetValue<string>(),
            UptimeMs = payload["uptimeMs"]?.GetValue<int>(),
            RawPayload = payload.DeepClone(),
        };
    }
}
