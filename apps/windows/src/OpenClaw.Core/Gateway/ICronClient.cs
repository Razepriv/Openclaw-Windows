namespace OpenClaw.Core.Gateway;

/// <summary>
/// Transport-agnostic contract for the <c>cron.*</c> RPCs. Phase 5's
/// <c>CronEditorWindow</c> depends on this interface so the tray code can
/// survive reconnects: the concrete <see cref="CronClient"/> is constructed
/// fresh for each <see cref="GatewayClient"/>, but the service wrapper in
/// the tray implements this interface over the "current" client and is the
/// singleton the UI actually talks to.
/// </summary>
public interface ICronClient
{
    Task<CronListResult> ListAsync(
        bool includeDisabled = true,
        int? limit = null,
        int? offset = null,
        string? query = null,
        CancellationToken cancellationToken = default);

    Task<CronOperationResult> AddAsync(CronJobCreate create, CancellationToken cancellationToken = default);

    Task<CronOperationResult> UpdateAsync(string jobId, CronJobPatch patch, CancellationToken cancellationToken = default);

    Task<CronOperationResult> RemoveAsync(string jobId, CancellationToken cancellationToken = default);

    Task<CronOperationResult> RunAsync(string jobId, string mode = "force", CancellationToken cancellationToken = default);
}
