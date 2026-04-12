namespace OpenClaw.Core.Gateway;

/// <summary>
/// Transport-agnostic contract for the <c>sessions.*</c> RPCs the Windows
/// tray's Phase 5 Sessions window depends on. The tray binds to this
/// interface rather than directly to <see cref="SessionsClient"/> so
/// concrete clients can be swapped at reconnect time.
/// </summary>
public interface ISessionsClient
{
    Task<SessionsListResult> ListAsync(
        int? limit = null,
        bool includeDerivedTitles = true,
        bool includeLastMessage = true,
        string? search = null,
        CancellationToken cancellationToken = default);

    Task<SessionsPreviewResult> PreviewAsync(
        IReadOnlyList<string> keys,
        int? limit = null,
        int? maxChars = null,
        CancellationToken cancellationToken = default);

    Task<SessionsUsageSnapshot> GetUsageAsync(
        string? key = null,
        string? startDate = null,
        string? endDate = null,
        int? limit = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Event stream that raises <c>sessions.changed</c> events from the live
/// gateway. Hooked by the Sessions window to drive live refresh.
/// </summary>
public interface ISessionsEventStream
{
    event EventHandler<SessionsChangedEvent>? SessionsChanged;
}
