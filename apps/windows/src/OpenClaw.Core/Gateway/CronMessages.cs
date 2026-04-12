using System.Text.Json.Nodes;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// A cron schedule, mirroring <c>CronScheduleSchema</c> in
/// <c>src/gateway/protocol/schema/cron.ts</c>. The gateway accepts three
/// shapes: an absolute <c>at</c> timestamp, a recurring <c>every</c>
/// interval, or a classic <c>cron</c> expression with timezone. Phase 5's
/// tray UI primarily works with <c>every</c> and <c>cron</c>.
/// </summary>
public sealed class CronSchedule
{
    public required string Kind { get; init; } // "at" | "every" | "cron"
    public string? At { get; init; }
    public long? EveryMs { get; init; }
    public long? AnchorMs { get; init; }
    public string? Expression { get; init; }
    public string? Timezone { get; init; }
    public long? StaggerMs { get; init; }

    public static CronSchedule CreateEvery(long everyMs, long? anchorMs = null) => new()
    {
        Kind = "every",
        EveryMs = everyMs,
        AnchorMs = anchorMs,
    };

    public static CronSchedule CreateAt(string isoTimestamp) => new()
    {
        Kind = "at",
        At = isoTimestamp,
    };

    public static CronSchedule CreateExpression(string expression, string? tz = null) => new()
    {
        Kind = "cron",
        Expression = expression,
        Timezone = tz,
    };
}

/// <summary>
/// The payload a cron job executes — either a raw system event or an
/// agent turn that will produce a user-visible response.
/// </summary>
public sealed class CronPayload
{
    public required string Kind { get; init; } // "systemEvent" | "agentTurn"
    public string? Text { get; init; }
    public string? Message { get; init; }
    public string? Model { get; init; }
    public string? Thinking { get; init; }
    public IReadOnlyList<string>? ToolsAllow { get; init; }
    public IReadOnlyList<string>? Fallbacks { get; init; }
    public long? TimeoutSeconds { get; init; }
    public bool? LightContext { get; init; }

    public static CronPayload SystemEvent(string text) => new()
    {
        Kind = "systemEvent",
        Text = text,
    };

    public static CronPayload AgentTurn(string message) => new()
    {
        Kind = "agentTurn",
        Message = message,
    };
}

/// <summary>
/// A single cron job as returned by <c>cron.list</c>. Only the fields the
/// Windows tray renders are surfaced; the full raw payload is preserved
/// in <see cref="RawPayload"/> so future UI work doesn't have to reshape
/// the model.
/// </summary>
public sealed class CronJob
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public required bool Enabled { get; init; }
    public string? SessionKey { get; init; }
    public string? SessionTarget { get; init; }
    public string? WakeMode { get; init; }
    public long CreatedAtMs { get; init; }
    public long UpdatedAtMs { get; init; }
    public CronSchedule? Schedule { get; init; }
    public CronPayload? Payload { get; init; }
    public long? NextRunAtMs { get; init; }
    public long? LastRunAtMs { get; init; }
    public string? LastRunStatus { get; init; }
    public string? LastError { get; init; }
    public long? LastDurationMs { get; init; }
    public int ConsecutiveErrors { get; init; }
    public JsonNode? RawPayload { get; init; }
}

/// <summary>Result of <c>cron.list</c> (paged).</summary>
public sealed class CronListResult
{
    public required bool Ok { get; init; }
    public required IReadOnlyList<CronJob> Jobs { get; init; }
    public int? Total { get; init; }
    public int? Limit { get; init; }
    public int? Offset { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static CronListResult Failure(string code, string message) => new()
    {
        Ok = false,
        Jobs = Array.Empty<CronJob>(),
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>Params used to create a new cron job via <c>cron.add</c>.</summary>
public sealed class CronJobCreate
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public bool Enabled { get; init; } = true;
    public string? SessionKey { get; init; }
    public required CronSchedule Schedule { get; init; }
    public string SessionTarget { get; init; } = "main";
    public string WakeMode { get; init; } = "next-heartbeat";
    public required CronPayload Payload { get; init; }
    public bool? DeleteAfterRun { get; init; }
}

/// <summary>
/// Patch shape used for <c>cron.update</c>. Every field is optional — only
/// supplied fields are sent to the gateway.
/// </summary>
public sealed class CronJobPatch
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public bool? Enabled { get; init; }
    public string? SessionKey { get; init; }
    public CronSchedule? Schedule { get; init; }
    public string? SessionTarget { get; init; }
    public string? WakeMode { get; init; }
    public CronPayload? Payload { get; init; }
    public bool? DeleteAfterRun { get; init; }
}

/// <summary>Result of a single-job operation (add, update, remove, run).</summary>
public sealed class CronOperationResult
{
    public required bool Ok { get; init; }
    public string? JobId { get; init; }
    public CronJob? Job { get; init; }
    public bool? Removed { get; init; }
    public bool? Ran { get; init; }
    public string? Reason { get; init; }
    public JsonNode? RawPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static CronOperationResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>
/// A cron method name constants bag. Keep in sync with
/// <c>src/gateway/server-methods/cron.ts</c>.
/// </summary>
public static class CronCommands
{
    public const string List = "cron.list";
    public const string Status = "cron.status";
    public const string Add = "cron.add";
    public const string Update = "cron.update";
    public const string Remove = "cron.remove";
    public const string Run = "cron.run";
    public const string Runs = "cron.runs";

    public static readonly IReadOnlyList<string> All = new[] { List, Status, Add, Update, Remove, Run, Runs };
}
