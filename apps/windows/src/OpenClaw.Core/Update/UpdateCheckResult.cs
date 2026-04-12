namespace OpenClaw.Core.Update;

/// <summary>
/// Result of an <see cref="IUpdateChecker.CheckAsync"/> call. Encodes the
/// four possible outcomes — up to date, update available, no entries
/// for this channel, transport / parse failure — with the fields the
/// UI needs to render each state.
/// </summary>
public sealed class UpdateCheckResult
{
    public required UpdateCheckStatus Status { get; init; }
    public required Version CurrentVersion { get; init; }
    public string Channel { get; init; } = "stable";
    public AppcastItem? LatestItem { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public bool IsUpdateAvailable => Status == UpdateCheckStatus.UpdateAvailable;

    public static UpdateCheckResult UpToDate(Version current, string channel, AppcastItem? latest) => new()
    {
        Status = UpdateCheckStatus.UpToDate,
        CurrentVersion = current,
        Channel = channel,
        LatestItem = latest,
    };

    public static UpdateCheckResult Available(Version current, string channel, AppcastItem latest) => new()
    {
        Status = UpdateCheckStatus.UpdateAvailable,
        CurrentVersion = current,
        Channel = channel,
        LatestItem = latest,
    };

    public static UpdateCheckResult NoItems(Version current, string channel) => new()
    {
        Status = UpdateCheckStatus.NoItems,
        CurrentVersion = current,
        Channel = channel,
    };

    public static UpdateCheckResult Failure(Version current, string channel, string code, string message) => new()
    {
        Status = UpdateCheckStatus.Failed,
        CurrentVersion = current,
        Channel = channel,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

public enum UpdateCheckStatus
{
    UpToDate,
    UpdateAvailable,
    NoItems,
    Failed,
}
