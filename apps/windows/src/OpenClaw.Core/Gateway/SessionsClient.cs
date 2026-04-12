using System.Text.Json.Nodes;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Concrete <see cref="ISessionsClient"/> that wraps a live
/// <see cref="GatewayClient"/>. Constructed fresh on every reconnect — the
/// tray's long-lived service forwards calls to the most recent instance.
/// </summary>
public sealed class SessionsClient : ISessionsClient
{
    private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PreviewTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan UsageTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SubscribeTimeout = TimeSpan.FromSeconds(5);

    private readonly GatewayClient _client;

    public SessionsClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>
    /// Phase 11 bug fix: the gateway only broadcasts <c>sessions.changed</c>
    /// events to connection ids that have explicitly called
    /// <c>sessions.subscribe</c>. The connection service fires this on
    /// every reconnect so the Sessions window's live refresh actually
    /// receives events.
    /// </summary>
    public async Task SubscribeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _client.RequestAsync(
                SessionsCommands.Subscribe,
                parameters: JsonNode.Parse("{}"),
                timeout: SubscribeTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch
        {
            // Subscribe is a best-effort call. If it fails the window
            // still works via manual refresh — no reason to kill the
            // whole reconnect path.
        }
    }

    public async Task<SessionsListResult> ListAsync(
        int? limit = null,
        bool includeDerivedTitles = true,
        bool includeLastMessage = true,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var node = new JsonObject
        {
            ["includeDerivedTitles"] = includeDerivedTitles,
            ["includeLastMessage"] = includeLastMessage,
        };
        if (limit.HasValue) node["limit"] = limit.Value;
        if (!string.IsNullOrWhiteSpace(search)) node["search"] = search;

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                SessionsCommands.List,
                node,
                timeout: ListTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return SessionsListResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return SessionsListResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "sessions.list failed");
        }

        return new SessionsListResult
        {
            Ok = true,
            Sessions = ParseSessionSummaries(payload),
            TimestampMs = payload["ts"]?.GetValue<long>(),
            RawPayload = payload.DeepClone(),
        };
    }

    public async Task<SessionsPreviewResult> PreviewAsync(
        IReadOnlyList<string> keys,
        int? limit = null,
        int? maxChars = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return new SessionsPreviewResult { Ok = true, Previews = Array.Empty<SessionPreview>() };
        }
        var keysArray = new JsonArray();
        foreach (var k in keys)
        {
            if (!string.IsNullOrWhiteSpace(k)) keysArray.Add(k);
        }
        var node = new JsonObject { ["keys"] = keysArray };
        if (limit.HasValue) node["limit"] = limit.Value;
        if (maxChars.HasValue) node["maxChars"] = maxChars.Value;

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                SessionsCommands.Preview,
                node,
                timeout: PreviewTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return SessionsPreviewResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return SessionsPreviewResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "sessions.preview failed");
        }

        return new SessionsPreviewResult
        {
            Ok = true,
            TimestampMs = payload["ts"]?.GetValue<long>(),
            Previews = ParsePreviews(payload["previews"] as JsonArray),
        };
    }

    public async Task<SessionsUsageSnapshot> GetUsageAsync(
        string? key = null,
        string? startDate = null,
        string? endDate = null,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var node = new JsonObject();
        if (!string.IsNullOrWhiteSpace(key)) node["key"] = key;
        if (!string.IsNullOrWhiteSpace(startDate)) node["startDate"] = startDate;
        if (!string.IsNullOrWhiteSpace(endDate)) node["endDate"] = endDate;
        if (limit.HasValue) node["limit"] = limit.Value;

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                SessionsCommands.Usage,
                node,
                timeout: UsageTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return SessionsUsageSnapshot.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return SessionsUsageSnapshot.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "sessions.usage failed");
        }

        var totals = payload["totals"] as JsonObject;
        var sessionsArr = payload["sessions"] as JsonArray;
        return new SessionsUsageSnapshot
        {
            Ok = true,
            UpdatedAtMs = payload["updatedAt"]?.GetValue<long>(),
            StartDate = payload["startDate"]?.GetValue<string>(),
            EndDate = payload["endDate"]?.GetValue<string>(),
            TotalCost = totals?["totalCost"]?.GetValue<double>()
                     ?? payload["totalCost"]?.GetValue<double>(),
            TotalInputTokens = totals?["inputTokens"]?.GetValue<long>()
                            ?? payload["totalInputTokens"]?.GetValue<long>(),
            TotalOutputTokens = totals?["outputTokens"]?.GetValue<long>()
                             ?? payload["totalOutputTokens"]?.GetValue<long>(),
            SessionCount = sessionsArr?.Count ?? 0,
            RawPayload = payload.DeepClone(),
        };
    }

    // ---- Parsing helpers ------------------------------------------------------

    private static IReadOnlyList<SessionSummary> ParseSessionSummaries(JsonObject payload)
    {
        var array = payload["sessions"] as JsonArray
                 ?? payload["items"] as JsonArray;
        if (array is null) return Array.Empty<SessionSummary>();
        var list = new List<SessionSummary>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;
            var summary = ParseSummary(obj);
            if (summary is not null) list.Add(summary);
        }
        return list;
    }

    private static SessionSummary? ParseSummary(JsonObject obj)
    {
        try
        {
            var key = obj["key"]?.GetValue<string>();
            if (string.IsNullOrEmpty(key)) return null;
            var totals = obj["totals"] as JsonObject;
            return new SessionSummary
            {
                Key = key,
                AgentId = obj["agentId"]?.GetValue<string>(),
                Label = obj["label"]?.GetValue<string>(),
                Title = obj["title"]?.GetValue<string>()
                     ?? obj["derivedTitle"]?.GetValue<string>(),
                LastMessage = obj["lastMessage"]?.GetValue<string>()
                           ?? obj["lastMessagePreview"]?.GetValue<string>(),
                Model = obj["model"]?.GetValue<string>(),
                UpdatedAtMs = obj["updatedAt"]?.GetValue<long>()
                           ?? obj["updatedAtMs"]?.GetValue<long>(),
                LastActiveAtMs = obj["lastActiveAt"]?.GetValue<long>()
                              ?? obj["lastActiveAtMs"]?.GetValue<long>(),
                InputTokens = totals?["inputTokens"]?.GetValue<int>(),
                OutputTokens = totals?["outputTokens"]?.GetValue<int>(),
                CostUsd = totals?["totalCost"]?.GetValue<double>(),
                RawPayload = obj.DeepClone(),
            };
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<SessionPreview> ParsePreviews(JsonArray? array)
    {
        if (array is null) return Array.Empty<SessionPreview>();
        var list = new List<SessionPreview>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;
            var key = obj["key"]?.GetValue<string>();
            if (string.IsNullOrEmpty(key)) continue;
            var items = ParsePreviewItems(obj["items"] as JsonArray);
            list.Add(new SessionPreview
            {
                Key = key,
                Status = obj["status"]?.GetValue<string>(),
                Items = items,
            });
        }
        return list;
    }

    private static IReadOnlyList<SessionPreviewItem> ParsePreviewItems(JsonArray? array)
    {
        if (array is null) return Array.Empty<SessionPreviewItem>();
        var list = new List<SessionPreviewItem>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonObject obj) continue;
            try
            {
                list.Add(new SessionPreviewItem
                {
                    Role = obj["role"]?.GetValue<string>(),
                    Text = obj["text"]?.GetValue<string>()
                        ?? obj["preview"]?.GetValue<string>(),
                    Ts = obj["ts"]?.GetValue<long>(),
                });
            }
            catch
            {
                // Skip malformed entries.
            }
        }
        return list;
    }
}
