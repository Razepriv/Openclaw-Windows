using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Thin wrapper around <see cref="GatewayClient"/> for the
/// <c>device.pair.*</c> RPCs. Mirrors <c>src/gateway/server-methods/devices.ts</c>.
/// </summary>
public sealed class PairingClient : IPairingClient
{
    public const string ListMethod = "device.pair.list";
    public const string ApproveMethod = "device.pair.approve";
    public const string RejectMethod = "device.pair.reject";
    public const string RemoveMethod = "device.pair.remove";

    private readonly GatewayClient _client;

    public PairingClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<DevicePairListResult> ListAsync(CancellationToken cancellationToken = default)
    {
        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                ListMethod,
                parameters: JsonNode.Parse("{}"),
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return DevicePairListResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return DevicePairListResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "device.pair.list failed");
        }

        var pending = ParsePendingList(payload["pending"] as JsonArray);
        var paired = ParsePairedList(payload["paired"] as JsonArray);

        return new DevicePairListResult
        {
            Ok = true,
            Pending = pending,
            Paired = paired,
        };
    }

    public async Task<DevicePairApproveResult> ApproveAsync(string requestId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        var node = JsonSerializer.SerializeToNode(new DevicePairIdDto { RequestId = requestId }, ProtocolJson.Options);

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                ApproveMethod,
                node,
                timeout: TimeSpan.FromSeconds(10),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return DevicePairApproveResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return DevicePairApproveResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "device.pair.approve failed");
        }

        return new DevicePairApproveResult
        {
            Ok = true,
            RequestId = payload["requestId"]?.GetValue<string>() ?? requestId,
            Device = ParsePairedDevice(payload["device"] as JsonObject),
        };
    }

    public async Task<DevicePairOperationResult> RejectAsync(string requestId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        var node = JsonSerializer.SerializeToNode(new DevicePairIdDto { RequestId = requestId }, ProtocolJson.Options);
        return await InvokeSimpleAsync(RejectMethod, node, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DevicePairOperationResult> RemoveAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        var node = JsonSerializer.SerializeToNode(new DevicePairRemoveDto { DeviceId = deviceId }, ProtocolJson.Options);
        return await InvokeSimpleAsync(RemoveMethod, node, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DevicePairOperationResult> InvokeSimpleAsync(
        string method,
        JsonNode? node,
        CancellationToken cancellationToken)
    {
        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                method,
                node,
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return DevicePairOperationResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok)
        {
            return DevicePairOperationResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? $"{method} failed");
        }

        string? deviceId = null;
        if (response.Payload is JsonObject payload)
        {
            deviceId = payload["deviceId"]?.GetValue<string>();
        }
        return DevicePairOperationResult.Success(deviceId);
    }

    private static IReadOnlyList<PendingPairingRequest> ParsePendingList(JsonArray? array)
    {
        if (array is null) return Array.Empty<PendingPairingRequest>();
        var list = new List<PendingPairingRequest>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;
            try
            {
                list.Add(new PendingPairingRequest
                {
                    RequestId = obj["requestId"]?.GetValue<string>() ?? string.Empty,
                    DeviceId = obj["deviceId"]?.GetValue<string>() ?? string.Empty,
                    PublicKey = obj["publicKey"]?.GetValue<string>() ?? string.Empty,
                    DisplayName = obj["displayName"]?.GetValue<string>(),
                    Platform = obj["platform"]?.GetValue<string>(),
                    DeviceFamily = obj["deviceFamily"]?.GetValue<string>(),
                    ClientId = obj["clientId"]?.GetValue<string>(),
                    ClientMode = obj["clientMode"]?.GetValue<string>(),
                    Role = obj["role"]?.GetValue<string>(),
                    Scopes = ParseStringArray(obj["scopes"] as JsonArray),
                    RemoteIp = obj["remoteIp"]?.GetValue<string>(),
                    Silent = obj["silent"]?.GetValue<bool>() ?? false,
                    IsRepair = obj["isRepair"]?.GetValue<bool>() ?? false,
                    Ts = obj["ts"]?.GetValue<long>() ?? 0L,
                });
            }
            catch
            {
                // Skip malformed entries — don't kill the whole list.
            }
        }
        return list;
    }

    private static IReadOnlyList<PairedDevice> ParsePairedList(JsonArray? array)
    {
        if (array is null) return Array.Empty<PairedDevice>();
        var list = new List<PairedDevice>(array.Count);
        foreach (var item in array)
        {
            var device = ParsePairedDevice(item as JsonObject);
            if (device is not null) list.Add(device);
        }
        return list;
    }

    private static PairedDevice? ParsePairedDevice(JsonObject? obj)
    {
        if (obj is null) return null;
        try
        {
            var deviceId = obj["deviceId"]?.GetValue<string>();
            if (string.IsNullOrEmpty(deviceId)) return null;
            return new PairedDevice
            {
                DeviceId = deviceId,
                DisplayName = obj["displayName"]?.GetValue<string>(),
                Platform = obj["platform"]?.GetValue<string>(),
                Role = obj["role"]?.GetValue<string>(),
                PairedAtMs = obj["pairedAtMs"]?.GetValue<long>(),
                LastSeenMs = obj["lastSeenMs"]?.GetValue<long>(),
                RawPayload = obj.DeepClone(),
            };
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<string>? ParseStringArray(JsonArray? array)
    {
        if (array is null) return null;
        var list = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var s))
            {
                list.Add(s);
            }
        }
        return list;
    }

    private sealed class DevicePairIdDto
    {
        [JsonPropertyName("requestId")]
        public required string RequestId { get; init; }
    }

    private sealed class DevicePairRemoveDto
    {
        [JsonPropertyName("deviceId")]
        public required string DeviceId { get; init; }
    }
}
