using System.Text.Json.Nodes;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// A single session summary returned by <c>sessions.list</c>. The gateway
/// returns a far richer shape than the Windows tray renders (see
/// <c>listSessionsFromStore</c> in <c>src/sessions/store.ts</c>) — we only
/// surface the fields the Sessions window shows and keep the rest in
/// <see cref="RawPayload"/> for future use.
/// </summary>
public sealed class SessionSummary
{
    public required string Key { get; init; }
    public string? AgentId { get; init; }
    public string? Label { get; init; }
    public string? Title { get; init; }
    public string? LastMessage { get; init; }
    public string? Model { get; init; }
    public long? UpdatedAtMs { get; init; }
    public long? LastActiveAtMs { get; init; }
    public int? InputTokens { get; init; }
    public int? OutputTokens { get; init; }
    public double? CostUsd { get; init; }
    public JsonNode? RawPayload { get; init; }
}

/// <summary>Result of <c>sessions.list</c>.</summary>
public sealed class SessionsListResult
{
    public required bool Ok { get; init; }
    public required IReadOnlyList<SessionSummary> Sessions { get; init; }
    public long? TimestampMs { get; init; }
    public JsonNode? RawPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static SessionsListResult Failure(string code, string message) => new()
    {
        Ok = false,
        Sessions = Array.Empty<SessionSummary>(),
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>A single preview item — one user/agent turn from a session transcript.</summary>
public sealed class SessionPreviewItem
{
    public string? Role { get; init; }
    public string? Text { get; init; }
    public long? Ts { get; init; }
}

/// <summary>A preview for a single session key in a <c>sessions.preview</c> response.</summary>
public sealed class SessionPreview
{
    public required string Key { get; init; }
    public string? Status { get; init; }
    public required IReadOnlyList<SessionPreviewItem> Items { get; init; }
}

/// <summary>Result of <c>sessions.preview</c>.</summary>
public sealed class SessionsPreviewResult
{
    public required bool Ok { get; init; }
    public long? TimestampMs { get; init; }
    public required IReadOnlyList<SessionPreview> Previews { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static SessionsPreviewResult Failure(string code, string message) => new()
    {
        Ok = false,
        Previews = Array.Empty<SessionPreview>(),
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>
/// Lightweight summary of <c>sessions.usage</c>. Captures totals plus the
/// per-session sessions array (raw). The Windows tray renders a simple
/// rollup — total cost, top sessions by cost, daily totals — so we keep
/// most of the data in <see cref="RawPayload"/>.
/// </summary>
public sealed class SessionsUsageSnapshot
{
    public required bool Ok { get; init; }
    public long? UpdatedAtMs { get; init; }
    public string? StartDate { get; init; }
    public string? EndDate { get; init; }
    public double? TotalCost { get; init; }
    public long? TotalInputTokens { get; init; }
    public long? TotalOutputTokens { get; init; }
    public int SessionCount { get; init; }
    public JsonNode? RawPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static SessionsUsageSnapshot Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>
/// Typed view of a <c>sessions.changed</c> broadcast event from the
/// gateway. Raised whenever any session is created, updated, deleted, or
/// receives a new message. Phase 5 uses this to drive live refresh of the
/// Sessions window without polling.
/// </summary>
public sealed class SessionsChangedEvent
{
    public string? Reason { get; init; } // "send" | "steer" | "delete" | "reset" | "compact" | ...
    public string? SessionKey { get; init; }
    public string? AgentId { get; init; }
    public long Ts { get; init; }

    public const string EventName = "sessions.changed";
}

/// <summary>
/// Sessions method name constants bag. Keep in sync with
/// <c>src/gateway/server-methods/sessions.ts</c> + <c>usage.ts</c>.
/// </summary>
public static class SessionsCommands
{
    public const string List = "sessions.list";
    public const string Preview = "sessions.preview";
    public const string Subscribe = "sessions.subscribe";
    public const string Unsubscribe = "sessions.unsubscribe";
    public const string Usage = "sessions.usage";

    public static readonly IReadOnlyList<string> All = new[] { List, Preview, Subscribe, Unsubscribe, Usage };
}
