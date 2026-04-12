using System.Text.Json.Nodes;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Concrete <see cref="IChannelsClient"/> wrapping a live
/// <see cref="GatewayClient"/>. Parses <c>channels.status</c> into a
/// flat list of channels, each with its accounts.
/// </summary>
public sealed class ChannelsClient : IChannelsClient
{
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LogoutTimeout = TimeSpan.FromSeconds(15);

    private readonly GatewayClient _client;

    public ChannelsClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<ChannelsStatusSnapshot> GetStatusAsync(bool probe = false, CancellationToken cancellationToken = default)
    {
        var node = new JsonObject();
        if (probe) node["probe"] = true;

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                ChannelsCommands.Status,
                node,
                timeout: probe ? ProbeTimeout : StatusTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return ChannelsStatusSnapshot.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return ChannelsStatusSnapshot.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "channels.status failed");
        }

        var channels = ParseChannels(payload);
        return new ChannelsStatusSnapshot
        {
            Ok = true,
            TimestampMs = payload["ts"]?.GetValue<long>(),
            Channels = channels,
            RawPayload = payload.DeepClone(),
        };
    }

    public async Task<ChannelsLogoutResult> LogoutAsync(string channel, string? accountId = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        var node = new JsonObject { ["channel"] = channel };
        if (!string.IsNullOrWhiteSpace(accountId)) node["accountId"] = accountId;

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                ChannelsCommands.Logout,
                node,
                timeout: LogoutTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return ChannelsLogoutResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok)
        {
            return ChannelsLogoutResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "channels.logout failed");
        }

        return new ChannelsLogoutResult
        {
            Ok = true,
            Channel = channel,
            AccountId = accountId,
        };
    }

    // ---- Parsing helpers --------------------------------------------------

    private static IReadOnlyList<ChannelSummary> ParseChannels(JsonObject payload)
    {
        var order = payload["channelOrder"] as JsonArray;
        var labels = payload["channelLabels"] as JsonObject;
        var detailLabels = payload["channelDetailLabels"] as JsonObject;
        var systemImages = payload["channelSystemImages"] as JsonObject;
        var accountsByChannel = payload["channelAccounts"] as JsonObject;
        var defaultAccountIds = payload["channelDefaultAccountId"] as JsonObject;

        var result = new List<ChannelSummary>();
        if (order is null && accountsByChannel is null) return result;

        // Prefer explicit ordering; fall back to enumerating the accounts
        // map if order isn't present for whatever reason.
        IEnumerable<string> channelIds;
        if (order is not null)
        {
            var ids = new List<string>(order.Count);
            foreach (var item in order)
            {
                if (item is JsonValue v && v.TryGetValue<string>(out var id) && !string.IsNullOrEmpty(id))
                {
                    ids.Add(id);
                }
            }
            channelIds = ids;
        }
        else
        {
            channelIds = accountsByChannel!.Select(kvp => kvp.Key);
        }

        foreach (var id in channelIds)
        {
            var accountsArr = accountsByChannel?[id] as JsonArray;
            var accounts = ParseAccounts(accountsArr);
            result.Add(new ChannelSummary
            {
                ChannelId = id,
                Label = labels?[id]?.GetValue<string>(),
                DetailLabel = detailLabels?[id]?.GetValue<string>(),
                SystemImage = systemImages?[id]?.GetValue<string>(),
                Accounts = accounts,
                DefaultAccountId = defaultAccountIds?[id]?.GetValue<string>(),
            });
        }
        return result;
    }

    private static IReadOnlyList<ChannelAccountSnapshot> ParseAccounts(JsonArray? array)
    {
        if (array is null) return Array.Empty<ChannelAccountSnapshot>();
        var list = new List<ChannelAccountSnapshot>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;
            var account = ParseAccount(obj);
            if (account is not null) list.Add(account);
        }
        return list;
    }

    private static ChannelAccountSnapshot? ParseAccount(JsonObject obj)
    {
        try
        {
            var accountId = obj["accountId"]?.GetValue<string>();
            if (string.IsNullOrEmpty(accountId)) return null;

            List<string>? allowFrom = null;
            if (obj["allowFrom"] is JsonArray allowFromArr)
            {
                allowFrom = new List<string>(allowFromArr.Count);
                foreach (var entry in allowFromArr)
                {
                    if (entry is JsonValue v && v.TryGetValue<string>(out var s)) allowFrom.Add(s);
                }
            }

            return new ChannelAccountSnapshot
            {
                AccountId = accountId,
                Name = obj["name"]?.GetValue<string>(),
                Enabled = obj["enabled"]?.GetValue<bool>(),
                Configured = obj["configured"]?.GetValue<bool>(),
                Linked = obj["linked"]?.GetValue<bool>(),
                Running = obj["running"]?.GetValue<bool>(),
                Connected = obj["connected"]?.GetValue<bool>(),
                ReconnectAttempts = obj["reconnectAttempts"]?.GetValue<int>(),
                LastConnectedAtMs = obj["lastConnectedAt"]?.GetValue<long>(),
                LastError = obj["lastError"]?.GetValue<string>(),
                HealthState = obj["healthState"]?.GetValue<string>(),
                LastInboundAtMs = obj["lastInboundAt"]?.GetValue<long>(),
                LastOutboundAtMs = obj["lastOutboundAt"]?.GetValue<long>(),
                Busy = obj["busy"]?.GetValue<bool>(),
                ActiveRuns = obj["activeRuns"]?.GetValue<int>(),
                Mode = obj["mode"]?.GetValue<string>(),
                DmPolicy = obj["dmPolicy"]?.GetValue<string>(),
                AllowFrom = allowFrom,
                RawPayload = obj.DeepClone(),
            };
        }
        catch
        {
            return null;
        }
    }
}
