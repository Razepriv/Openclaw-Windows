using System.Text.Json.Nodes;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Concrete <see cref="ICronClient"/> wrapping a live
/// <see cref="GatewayClient"/>. All failures are captured into a
/// <see cref="CronOperationResult"/> — the UI never has to catch raw
/// exceptions from this client.
/// </summary>
public sealed class CronClient : ICronClient
{
    private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MutationTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(30);

    private readonly GatewayClient _client;

    public CronClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<CronListResult> ListAsync(
        bool includeDisabled = true,
        int? limit = null,
        int? offset = null,
        string? query = null,
        CancellationToken cancellationToken = default)
    {
        var node = new JsonObject
        {
            ["includeDisabled"] = includeDisabled,
        };
        if (limit.HasValue) node["limit"] = limit.Value;
        if (offset.HasValue) node["offset"] = offset.Value;
        if (!string.IsNullOrWhiteSpace(query)) node["query"] = query;

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                CronCommands.List,
                node,
                timeout: ListTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return CronListResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return CronListResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "cron.list failed");
        }

        var jobs = ParseJobList(payload);
        return new CronListResult
        {
            Ok = true,
            Jobs = jobs,
            Total = payload["total"]?.GetValue<int>(),
            Limit = payload["limit"]?.GetValue<int>(),
            Offset = payload["offset"]?.GetValue<int>(),
        };
    }

    public async Task<CronOperationResult> AddAsync(CronJobCreate create, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(create);
        var node = SerializeCreate(create);

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                CronCommands.Add,
                node,
                timeout: MutationTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return CronOperationResult.Failure("TRANSPORT", ex.Message);
        }

        return BuildOperationResult(response, treatAsJobPayload: true);
    }

    public async Task<CronOperationResult> UpdateAsync(string jobId, CronJobPatch patch, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        ArgumentNullException.ThrowIfNull(patch);
        var node = new JsonObject
        {
            ["id"] = jobId,
            ["patch"] = SerializePatch(patch),
        };

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                CronCommands.Update,
                node,
                timeout: MutationTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return CronOperationResult.Failure("TRANSPORT", ex.Message);
        }

        return BuildOperationResult(response, treatAsJobPayload: true);
    }

    public async Task<CronOperationResult> RemoveAsync(string jobId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        var node = new JsonObject { ["id"] = jobId };

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                CronCommands.Remove,
                node,
                timeout: MutationTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return CronOperationResult.Failure("TRANSPORT", ex.Message);
        }

        var result = BuildOperationResult(response, treatAsJobPayload: false);
        if (result.Ok && response.Payload is JsonObject payload)
        {
            return new CronOperationResult
            {
                Ok = true,
                JobId = jobId,
                Removed = payload["removed"]?.GetValue<bool>() ?? true,
                RawPayload = payload.DeepClone(),
            };
        }
        return result;
    }

    public async Task<CronOperationResult> RunAsync(string jobId, string mode = "force", CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        var node = new JsonObject
        {
            ["id"] = jobId,
            ["mode"] = mode ?? "force",
        };

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                CronCommands.Run,
                node,
                timeout: RunTimeout,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return CronOperationResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok)
        {
            return CronOperationResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "cron.run failed");
        }

        if (response.Payload is not JsonObject payload)
        {
            return new CronOperationResult { Ok = true, JobId = jobId };
        }
        return new CronOperationResult
        {
            Ok = true,
            JobId = jobId,
            Ran = payload["ran"]?.GetValue<bool>(),
            Reason = payload["reason"]?.GetValue<string>(),
            RawPayload = payload.DeepClone(),
        };
    }

    // ---- Serialization helpers -------------------------------------------------

    private static JsonObject SerializeCreate(CronJobCreate create)
    {
        var node = new JsonObject
        {
            ["name"] = create.Name,
            ["enabled"] = create.Enabled,
            ["schedule"] = SerializeSchedule(create.Schedule),
            ["sessionTarget"] = create.SessionTarget,
            ["wakeMode"] = create.WakeMode,
            ["payload"] = SerializePayload(create.Payload),
        };
        if (!string.IsNullOrEmpty(create.Description)) node["description"] = create.Description;
        if (!string.IsNullOrEmpty(create.SessionKey)) node["sessionKey"] = create.SessionKey;
        if (create.DeleteAfterRun.HasValue) node["deleteAfterRun"] = create.DeleteAfterRun.Value;
        return node;
    }

    private static JsonObject SerializePatch(CronJobPatch patch)
    {
        var node = new JsonObject();
        if (!string.IsNullOrEmpty(patch.Name)) node["name"] = patch.Name;
        if (patch.Description is not null) node["description"] = patch.Description;
        if (patch.Enabled.HasValue) node["enabled"] = patch.Enabled.Value;
        if (!string.IsNullOrEmpty(patch.SessionKey)) node["sessionKey"] = patch.SessionKey;
        if (patch.Schedule is not null) node["schedule"] = SerializeSchedule(patch.Schedule);
        if (!string.IsNullOrEmpty(patch.SessionTarget)) node["sessionTarget"] = patch.SessionTarget;
        if (!string.IsNullOrEmpty(patch.WakeMode)) node["wakeMode"] = patch.WakeMode;
        if (patch.Payload is not null) node["payload"] = SerializePayload(patch.Payload);
        if (patch.DeleteAfterRun.HasValue) node["deleteAfterRun"] = patch.DeleteAfterRun.Value;
        return node;
    }

    private static JsonObject SerializeSchedule(CronSchedule schedule)
    {
        var node = new JsonObject { ["kind"] = schedule.Kind };
        switch (schedule.Kind)
        {
            case "at":
                node["at"] = schedule.At ?? throw new InvalidOperationException("CronSchedule.At is required for kind=at");
                break;
            case "every":
                node["everyMs"] = schedule.EveryMs ?? throw new InvalidOperationException("CronSchedule.EveryMs is required for kind=every");
                if (schedule.AnchorMs.HasValue) node["anchorMs"] = schedule.AnchorMs.Value;
                break;
            case "cron":
                node["expr"] = schedule.Expression ?? throw new InvalidOperationException("CronSchedule.Expression is required for kind=cron");
                if (!string.IsNullOrEmpty(schedule.Timezone)) node["tz"] = schedule.Timezone;
                if (schedule.StaggerMs.HasValue) node["staggerMs"] = schedule.StaggerMs.Value;
                break;
            default:
                throw new InvalidOperationException($"Unknown CronSchedule.Kind: {schedule.Kind}");
        }
        return node;
    }

    private static JsonObject SerializePayload(CronPayload payload)
    {
        var node = new JsonObject { ["kind"] = payload.Kind };
        switch (payload.Kind)
        {
            case "systemEvent":
                node["text"] = payload.Text ?? throw new InvalidOperationException("CronPayload.Text is required for kind=systemEvent");
                break;
            case "agentTurn":
                node["message"] = payload.Message ?? throw new InvalidOperationException("CronPayload.Message is required for kind=agentTurn");
                if (!string.IsNullOrEmpty(payload.Model)) node["model"] = payload.Model;
                if (!string.IsNullOrEmpty(payload.Thinking)) node["thinking"] = payload.Thinking;
                if (payload.TimeoutSeconds.HasValue) node["timeoutSeconds"] = payload.TimeoutSeconds.Value;
                if (payload.LightContext.HasValue) node["lightContext"] = payload.LightContext.Value;
                if (payload.ToolsAllow is not null)
                {
                    var arr = new JsonArray();
                    foreach (var tool in payload.ToolsAllow) arr.Add(tool);
                    node["toolsAllow"] = arr;
                }
                if (payload.Fallbacks is not null)
                {
                    var arr = new JsonArray();
                    foreach (var f in payload.Fallbacks) arr.Add(f);
                    node["fallbacks"] = arr;
                }
                break;
            default:
                throw new InvalidOperationException($"Unknown CronPayload.Kind: {payload.Kind}");
        }
        return node;
    }

    // ---- Parsing helpers -------------------------------------------------------

    private static CronOperationResult BuildOperationResult(ResponseFrame response, bool treatAsJobPayload)
    {
        if (!response.Ok)
        {
            return CronOperationResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "cron operation failed");
        }
        if (response.Payload is not JsonObject payload)
        {
            return new CronOperationResult { Ok = true };
        }
        var job = treatAsJobPayload ? ParseJob(payload) : null;
        return new CronOperationResult
        {
            Ok = true,
            Job = job,
            JobId = job?.Id ?? payload["id"]?.GetValue<string>() ?? payload["jobId"]?.GetValue<string>(),
            RawPayload = payload.DeepClone(),
        };
    }

    private static IReadOnlyList<CronJob> ParseJobList(JsonObject payload)
    {
        var array = payload["jobs"] as JsonArray
                 ?? payload["items"] as JsonArray
                 ?? payload["results"] as JsonArray;
        if (array is null) return Array.Empty<CronJob>();
        var list = new List<CronJob>(array.Count);
        foreach (var item in array)
        {
            if (item is JsonObject jobObj)
            {
                var job = ParseJob(jobObj);
                if (job is not null) list.Add(job);
            }
        }
        return list;
    }

    private static CronJob? ParseJob(JsonObject obj)
    {
        try
        {
            var id = obj["id"]?.GetValue<string>();
            var name = obj["name"]?.GetValue<string>();
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) return null;

            var state = obj["state"] as JsonObject;
            return new CronJob
            {
                Id = id,
                Name = name,
                Description = obj["description"]?.GetValue<string>(),
                Enabled = obj["enabled"]?.GetValue<bool>() ?? true,
                SessionKey = obj["sessionKey"]?.GetValue<string>(),
                SessionTarget = obj["sessionTarget"]?.GetValue<string>(),
                WakeMode = obj["wakeMode"]?.GetValue<string>(),
                CreatedAtMs = obj["createdAtMs"]?.GetValue<long>() ?? 0,
                UpdatedAtMs = obj["updatedAtMs"]?.GetValue<long>() ?? 0,
                Schedule = ParseSchedule(obj["schedule"] as JsonObject),
                Payload = ParsePayload(obj["payload"] as JsonObject),
                NextRunAtMs = state?["nextRunAtMs"]?.GetValue<long>(),
                LastRunAtMs = state?["lastRunAtMs"]?.GetValue<long>(),
                LastRunStatus = state?["lastRunStatus"]?.GetValue<string>()
                             ?? state?["lastStatus"]?.GetValue<string>(),
                LastError = state?["lastError"]?.GetValue<string>(),
                LastDurationMs = state?["lastDurationMs"]?.GetValue<long>(),
                ConsecutiveErrors = state?["consecutiveErrors"]?.GetValue<int>() ?? 0,
                RawPayload = obj.DeepClone(),
            };
        }
        catch
        {
            return null;
        }
    }

    private static CronSchedule? ParseSchedule(JsonObject? obj)
    {
        if (obj is null) return null;
        try
        {
            var kind = obj["kind"]?.GetValue<string>();
            if (string.IsNullOrEmpty(kind)) return null;
            return new CronSchedule
            {
                Kind = kind,
                At = obj["at"]?.GetValue<string>(),
                EveryMs = obj["everyMs"]?.GetValue<long>(),
                AnchorMs = obj["anchorMs"]?.GetValue<long>(),
                Expression = obj["expr"]?.GetValue<string>(),
                Timezone = obj["tz"]?.GetValue<string>(),
                StaggerMs = obj["staggerMs"]?.GetValue<long>(),
            };
        }
        catch
        {
            return null;
        }
    }

    private static CronPayload? ParsePayload(JsonObject? obj)
    {
        if (obj is null) return null;
        try
        {
            var kind = obj["kind"]?.GetValue<string>();
            if (string.IsNullOrEmpty(kind)) return null;
            List<string>? tools = null;
            if (obj["toolsAllow"] is JsonArray toolsArr)
            {
                tools = new List<string>(toolsArr.Count);
                foreach (var t in toolsArr)
                {
                    if (t is JsonValue v && v.TryGetValue<string>(out var s)) tools.Add(s);
                }
            }
            return new CronPayload
            {
                Kind = kind,
                Text = obj["text"]?.GetValue<string>(),
                Message = obj["message"]?.GetValue<string>(),
                Model = obj["model"]?.GetValue<string>(),
                Thinking = obj["thinking"]?.GetValue<string>(),
                TimeoutSeconds = obj["timeoutSeconds"]?.GetValue<long>(),
                ToolsAllow = tools,
            };
        }
        catch
        {
            return null;
        }
    }
}
