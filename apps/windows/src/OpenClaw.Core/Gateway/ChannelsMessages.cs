using System.Text.Json.Nodes;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// A single channel account row (Slack workspace, Telegram bot, etc.) as
/// returned under <c>channelAccounts[channelId]</c> by
/// <c>channels.status</c>. Matches <c>ChannelAccountSnapshotSchema</c> in
/// <c>src/gateway/protocol/schema/channels.ts</c>.
/// </summary>
public sealed class ChannelAccountSnapshot
{
    public required string AccountId { get; init; }
    public string? Name { get; init; }
    public bool? Enabled { get; init; }
    public bool? Configured { get; init; }
    public bool? Linked { get; init; }
    public bool? Running { get; init; }
    public bool? Connected { get; init; }
    public int? ReconnectAttempts { get; init; }
    public long? LastConnectedAtMs { get; init; }
    public string? LastError { get; init; }
    public string? HealthState { get; init; }
    public long? LastInboundAtMs { get; init; }
    public long? LastOutboundAtMs { get; init; }
    public bool? Busy { get; init; }
    public int? ActiveRuns { get; init; }
    public string? Mode { get; init; }
    public string? DmPolicy { get; init; }
    public IReadOnlyList<string>? AllowFrom { get; init; }
    public JsonNode? RawPayload { get; init; }
}

/// <summary>
/// A channel summary — all accounts for a single channel id, plus its
/// display metadata from <c>channelLabels</c>/<c>channelDetailLabels</c>.
/// </summary>
public sealed class ChannelSummary
{
    public required string ChannelId { get; init; }
    public string? Label { get; init; }
    public string? DetailLabel { get; init; }
    public string? SystemImage { get; init; }
    public required IReadOnlyList<ChannelAccountSnapshot> Accounts { get; init; }
    public string? DefaultAccountId { get; init; }
}

/// <summary>
/// Result of <c>channels.status</c>. Matches
/// <c>ChannelsStatusResultSchema</c>. The Windows tray renders one row per
/// channel+account pair in the Settings → Channels tab.
/// </summary>
public sealed class ChannelsStatusSnapshot
{
    public required bool Ok { get; init; }
    public long? TimestampMs { get; init; }
    public required IReadOnlyList<ChannelSummary> Channels { get; init; }
    public JsonNode? RawPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static ChannelsStatusSnapshot Failure(string code, string message) => new()
    {
        Ok = false,
        Channels = Array.Empty<ChannelSummary>(),
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>Result of <c>channels.logout</c>.</summary>
public sealed class ChannelsLogoutResult
{
    public required bool Ok { get; init; }
    public string? Channel { get; init; }
    public string? AccountId { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static ChannelsLogoutResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>
/// Method name constants for the channels RPCs that the Windows tray
/// consumes.
/// </summary>
public static class ChannelsCommands
{
    public const string Status = "channels.status";
    public const string Logout = "channels.logout";

    public static readonly IReadOnlyList<string> All = new[] { Status, Logout };
}
